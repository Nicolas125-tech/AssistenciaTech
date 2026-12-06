using System;
using System.Threading.Tasks;
using AssistenciaTech.Data;
using AssistenciaTech.Domain.States;
using AssistenciaTech.Extensions;
using AssistenciaTech.Models;
using AssistenciaTech.Services;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AssistenciaTech.Application.Tests.Services
{
    /// <summary>
    /// Testes da atomicidade entre transição de status da OS e baixa/estorno de estoque
    /// (C4) no OrdemServicoLifecycle. Usa Sqlite em memória (provedor relacional) com o
    /// EstoqueEngine real, para exercer a transação guardada por IsRelational().
    /// Segue o precedente de setup Sqlite de FaturamentoEngineTests.
    /// </summary>
    public class OrdemServicoLifecycleEstoqueTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly AppDbContext _context;
        private readonly OrdemServicoLifecycle _lifecycle;

        public OrdemServicoLifecycleEstoqueTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _context = new AppDbContext(options);
            _context.Database.EnsureCreated();

            var cacheMock = new Mock<IResilientCacheService>();
            var estoqueEngine = new EstoqueEngine(_context, cacheMock.Object, new Mock<ILogger<EstoqueEngine>>().Object);

            _lifecycle = new OrdemServicoLifecycle(
                _context,
                estoqueEngine,
                new Mock<INotificationService>().Object,
                new Mock<IEvidenciaStorage>().Object,
                new Mock<IAdminDashboardService>().Object,
                new Mock<ILogger<OrdemServicoLifecycle>>().Object);
        }

        public void Dispose()
        {
            _context.Database.EnsureDeleted();
            _context.Dispose();
            _connection.Dispose();
            GC.SuppressFinalize(this);
        }

        private AppDbContext GetFreshContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            return new AppDbContext(options);
        }

        private async Task SeedOsComPecaAsync(int osId, string status, DateTime? dataConclusao, int pecaId, int estoque, int quantidade)
        {
            // O Cliente é obrigatório: ClienteId é FK não-nula (DeleteBehavior.Restrict)
            // e o lifecycle carrega a OS com Include(o => o.Cliente). Num provedor
            // relacional (Sqlite) a navegação obrigatória vira INNER JOIN — sem a linha
            // do Cliente a OS some da consulta e AvancarStatusAsync retorna
            // "Ordem de serviço #... não encontrada.". Segue o padrão dos demais
            // testes do lifecycle, que sempre semeiam o Cliente.
            var cliente = new Cliente { Id = 1, Nome = "Cliente Teste", Cpf = "12345678901", Telefone = "4399999999" };
            var peca = new Peca { Id = pecaId, Nome = "Tela iPhone 13", QuantidadeEstoque = estoque, QuantidadeMinima = 1, ValorUnitario = 350 };
            var ordem = new OrdemServico
            {
                Id = osId,
                ClienteId = 1,
                Cliente = cliente,
                Equipamento = "iPhone 13",
                ProblemaRelatado = "Tela quebrada",
                Status = status,
                DataEntrada = DateTime.UtcNow,
                DataConclusao = dataConclusao
            };
            var osPeca = new OrdemServicoPeca { Id = osId, OrdemServicoId = osId, PecaId = pecaId, Quantidade = quantidade, ValorVenda = 350 };

            _context.Clientes.Add(cliente);
            _context.Pecas.Add(peca);
            _context.OrdensServico.Add(ordem);
            _context.OrdemServicoPecas.Add(osPeca);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
        }

        private async Task<(string Status, DateTime? DataConclusao, int Estoque)> ObterEstadoAsync(int osId, int pecaId)
        {
            await using var assertContext = GetFreshContext();
            var ordem = await assertContext.OrdensServico.FindAsync(osId);
            var peca = await assertContext.Pecas.FindAsync(pecaId);
            return (ordem!.Status, ordem.DataConclusao, peca!.QuantidadeEstoque);
        }

        [Fact]
        public async Task AvancarStatusAsync_ParaConcluido_ComEstoqueSuficiente_DeveDeduzirEstoqueEMudarStatus()
        {
            // Arrange
            await SeedOsComPecaAsync(osId: 200, status: OrdemServicoStateMachine.EmReparo, dataConclusao: null, pecaId: 1, estoque: 10, quantidade: 4);

            // Act
            var result = await _lifecycle.AvancarStatusAsync(200, OrdemServicoStateMachine.Concluido);

            // Assert
            result.Sucesso.Should().BeTrue();
            var estado = await ObterEstadoAsync(200, 1);
            estado.Status.Should().Be(OrdemServicoStateMachine.Concluido);
            estado.DataConclusao.Should().NotBeNull();
            estado.Estoque.Should().Be(6);
        }

        [Fact]
        public async Task AvancarStatusAsync_ParaConcluido_ComEstoqueInsuficiente_DeveFalharSemDeduzirENemMudarStatus()
        {
            // Arrange
            await SeedOsComPecaAsync(osId: 201, status: OrdemServicoStateMachine.EmReparo, dataConclusao: null, pecaId: 2, estoque: 1, quantidade: 3);

            // Act
            var result = await _lifecycle.AvancarStatusAsync(201, OrdemServicoStateMachine.Concluido);

            // Assert: a transição falha e não deixa a dedução persistida.
            result.Sucesso.Should().BeFalse();
            result.Mensagem.Should().Contain("insuficiente");
            var estado = await ObterEstadoAsync(201, 2);
            estado.Status.Should().Be(OrdemServicoStateMachine.EmReparo);
            estado.DataConclusao.Should().BeNull();
            estado.Estoque.Should().Be(1);
        }

        [Fact]
        public async Task AvancarStatusAsync_DeConcluidoParaEmReparo_DeveEstornarEstoqueEMudarStatus()
        {
            // Arrange: OS já concluída (estoque já baixado: saldo 6 de 10).
            await SeedOsComPecaAsync(osId: 202, status: OrdemServicoStateMachine.Concluido, dataConclusao: DateTime.UtcNow.AddHours(-1), pecaId: 3, estoque: 6, quantidade: 4);

            // Act
            var result = await _lifecycle.AvancarStatusAsync(202, OrdemServicoStateMachine.EmReparo);

            // Assert
            result.Sucesso.Should().BeTrue();
            var estado = await ObterEstadoAsync(202, 3);
            estado.Status.Should().Be(OrdemServicoStateMachine.EmReparo);
            estado.DataConclusao.Should().BeNull();
            estado.Estoque.Should().Be(10);
        }
    }
}
