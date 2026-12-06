using System;
using System.Threading.Tasks;
using AssistenciaTech.Data;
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
    /// Testes do branch relacional do EstoqueEngine (C4): a dedução condicional via
    /// ExecuteUpdateAsync e o estorno via UPDATE único só existem quando o provedor é
    /// relacional. O Sqlite em memória é relacional e exerce esse branch — o provedor
    /// InMemory usado nos testes existentes cai no branch de leitura+verificação+save.
    /// Segue o precedente de setup Sqlite de FaturamentoEngineTests.
    /// </summary>
    public class EstoqueEngineRelacionalTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly AppDbContext _context;
        private readonly EstoqueEngine _engine;
        private readonly Mock<IResilientCacheService> _cacheMock;

        public EstoqueEngineRelacionalTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _context = new AppDbContext(options);
            _context.Database.EnsureCreated();

            _cacheMock = new Mock<IResilientCacheService>();
            var loggerMock = new Mock<ILogger<EstoqueEngine>>();
            _engine = new EstoqueEngine(_context, _cacheMock.Object, loggerMock.Object);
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

        private async Task SeedOsComPecaAsync(int osId, int pecaId, string nomePeca, int estoque, int quantidade)
        {
            var peca = new Peca { Id = pecaId, Nome = nomePeca, QuantidadeEstoque = estoque, QuantidadeMinima = 1, ValorUnitario = 100 };
            var ordem = new OrdemServico { Id = osId, ClienteId = 1, Equipamento = "Notebook Dell", DataEntrada = DateTime.UtcNow };
            var osPeca = new OrdemServicoPeca { Id = osId, OrdemServicoId = osId, PecaId = pecaId, Quantidade = quantidade, ValorVenda = 100 };

            _context.Pecas.Add(peca);
            _context.OrdensServico.Add(ordem);
            _context.OrdemServicoPecas.Add(osPeca);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
        }

        private async Task<int> ObterEstoqueAsync(int pecaId)
        {
            await using var assertContext = GetFreshContext();
            var peca = await assertContext.Pecas.FindAsync(pecaId);
            return peca!.QuantidadeEstoque;
        }

        [Fact]
        public async Task DeduzirEstoqueAsync_Relacional_ComSaldoSuficiente_DeveDeduzirEstoque()
        {
            // Arrange
            await SeedOsComPecaAsync(osId: 100, pecaId: 1, nomePeca: "Tela iPhone 13", estoque: 10, quantidade: 4);

            // Act
            var result = await _engine.DeduzirEstoqueAsync(100);

            // Assert
            result.Sucesso.Should().BeTrue();
            (await ObterEstoqueAsync(1)).Should().Be(6);
            _cacheMock.Verify(c => c.RemoveAsync("Estoque_AlertasEstoque"), Times.Once);
        }

        [Fact]
        public async Task DeduzirEstoqueAsync_Relacional_ComEstoqueInsuficiente_DeveRetornarFalhaENaoAlterarSaldo()
        {
            // Arrange
            await SeedOsComPecaAsync(osId: 101, pecaId: 2, nomePeca: "Bateria MacBook", estoque: 1, quantidade: 3);

            // Act
            var result = await _engine.DeduzirEstoqueAsync(101);

            // Assert
            result.Sucesso.Should().BeFalse();
            result.Mensagem.Should().Contain("insuficiente");
            (await ObterEstoqueAsync(2)).Should().Be(1);
            _cacheMock.Verify(c => c.RemoveAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task DeduzirEstoqueAsync_Relacional_ComUmaPecaInsuficiente_NaoDeveDeixarBaixaParcial()
        {
            // Arrange: peça A tem saldo suficiente, peça B não. A dedução condicional
            // da peça A não pode ficar persistida quando a peça B falha.
            var pecaA = new Peca { Id = 3, Nome = "SSD 500GB", QuantidadeEstoque = 10, QuantidadeMinima = 1, ValorUnitario = 200 };
            var pecaB = new Peca { Id = 4, Nome = "Memória 16GB", QuantidadeEstoque = 1, QuantidadeMinima = 1, ValorUnitario = 300 };
            var ordem = new OrdemServico { Id = 102, ClienteId = 1, Equipamento = "PC Gamer", DataEntrada = DateTime.UtcNow };
            var osPecaA = new OrdemServicoPeca { Id = 10, OrdemServicoId = 102, PecaId = 3, Quantidade = 4, ValorVenda = 200 };
            var osPecaB = new OrdemServicoPeca { Id = 11, OrdemServicoId = 102, PecaId = 4, Quantidade = 3, ValorVenda = 300 };

            _context.Pecas.AddRange(pecaA, pecaB);
            _context.OrdensServico.Add(ordem);
            _context.OrdemServicoPecas.AddRange(osPecaA, osPecaB);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _engine.DeduzirEstoqueAsync(102);

            // Assert
            result.Sucesso.Should().BeFalse();
            result.Mensagem.Should().Contain("insuficiente");
            (await ObterEstoqueAsync(3)).Should().Be(10);
            (await ObterEstoqueAsync(4)).Should().Be(1);
        }

        [Fact]
        public async Task RestaurarEstoqueAsync_Relacional_ComPecas_DeveAumentarEstoque()
        {
            // Arrange
            await SeedOsComPecaAsync(osId: 103, pecaId: 5, nomePeca: "Conector USB-C", estoque: 5, quantidade: 5);

            // Act
            var result = await _engine.RestaurarEstoqueAsync(103);

            // Assert
            result.Sucesso.Should().BeTrue();
            (await ObterEstoqueAsync(5)).Should().Be(10);
            _cacheMock.Verify(c => c.RemoveAsync("Estoque_AlertasEstoque"), Times.Once);
        }
    }
}
