using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AssistenciaTech.Data;
using AssistenciaTech.Domain.States;
using AssistenciaTech.Extensions;
using AssistenciaTech.Models;
using AssistenciaTech.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace AssistenciaTech.Application.Tests.Services
{
    public class AdminDashboardServiceTests
    {
        private AppDbContext GetDbContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            return new AppDbContext(options);
        }

        private async Task SeedDataAsync(AppDbContext context)
        {
            var cliente1 = new Cliente { Id = 1, Nome = "João Silva", Cpf = "11111111111", Telefone = "11999999999" };
            var cliente2 = new Cliente { Id = 2, Nome = "Maria Santos", Cpf = "22222222222", Telefone = "11888888888" };

            context.Clientes.AddRange(cliente1, cliente2);

            var ordens = new List<OrdemServico>
            {
                new OrdemServico
                {
                    Id = 1, ClienteId = 1, Equipamento = "Notebook Dell", NumeroSerie = "SN-DELL-9981", ProblemaRelatado = "Não liga",
                    Status = OrdemServicoStateMachine.Recebido, ValorOrcamento = 100m, DataEntrada = DateTime.UtcNow.AddDays(-5)
                },
                new OrdemServico
                {
                    Id = 2, ClienteId = 2, Equipamento = "PC Gamer", ProblemaRelatado = "Lento",
                    Status = OrdemServicoStateMachine.EmAnalise, ValorOrcamento = 200m, DataEntrada = DateTime.UtcNow.AddDays(-4)
                },
                new OrdemServico
                {
                    Id = 3, ClienteId = 1, Equipamento = "MacBook Pro", ProblemaRelatado = "Teclado ruim",
                    Status = OrdemServicoStateMachine.Concluido, ValorOrcamento = 500m, DataEntrada = DateTime.UtcNow.AddDays(-3),
                    DataConclusao = DateTime.UtcNow.AddDays(-1)
                },
                new OrdemServico
                {
                    Id = 4, ClienteId = 2, Equipamento = "Monitor LG", ProblemaRelatado = "Sem imagem",
                    Status = OrdemServicoStateMachine.Entregue, ValorOrcamento = 300m, DataEntrada = DateTime.UtcNow.AddDays(-10),
                    DataConclusao = DateTime.UtcNow.AddDays(-5), DataEntregaCliente = DateTime.UtcNow.AddDays(-2)
                },
                new OrdemServico
                {
                    Id = 5, ClienteId = 1, Equipamento = "Impressora HP", ProblemaRelatado = "Não imprime",
                    Status = OrdemServicoStateMachine.Cancelado, ValorOrcamento = 150m, DataEntrada = DateTime.UtcNow.AddDays(-2)
                }
            };

            context.OrdensServico.AddRange(ordens);
            await context.SaveChangesAsync();
        }

        [Fact]
        public async Task GetDashboardDataAsync_WithoutFilters_ReturnsCorrectAggregations()
        {
            // Arrange
            using var context = GetDbContext();
            await SeedDataAsync(context);
            var service = new AdminDashboardService(context, Mock.Of<IEstoqueEngine>(), Mock.Of<IResilientCacheService>());

            // Act
            var result = await service.GetDashboardDataAsync(string.Empty, string.Empty);

            // Assert
            result.Should().NotBeNull();
            result.Ordens.Should().HaveCount(5);

            // Expected ordens ordered by DataEntrada descending
            result.Ordens.First().Id.Should().Be(5); // Newest
            result.Ordens.Last().Id.Should().Be(4); // Oldest

            result.ChartLabels.Should().BeEquivalentTo(new[]
            {
                OrdemServicoStateMachine.Recebido,
                OrdemServicoStateMachine.EmAnalise,
                OrdemServicoStateMachine.Concluido,
                OrdemServicoStateMachine.Entregue,
                OrdemServicoStateMachine.Cancelado
            });
            result.ChartData.Should().BeEquivalentTo(new[] { 1, 1, 1, 1, 1 });

            // TotalAbertas: apenas categoria Aberta (Recebido + EmAnalise -> 2; Cancelado nao conta como aberta)
            result.TotalAbertas.Should().Be(2);

            // EquipamentosProntos: categoria Pronta (Concluido -> 1)
            result.EquipamentosProntos.Should().Be(1);

            // FaturamentoPrevisto: categorias Aberta + Pronta (100 + 200 + 500 -> 800)
            result.FaturamentoPrevisto.Should().Be(800m);
        }

        [Fact]
        public async Task GetDashboardDataAsync_WithSearchString_ReturnsFilteredData()
        {
            // Arrange
            using var context = GetDbContext();
            await SeedDataAsync(context);
            var service = new AdminDashboardService(context, Mock.Of<IEstoqueEngine>(), Mock.Of<IResilientCacheService>());

            // Act 1: Search by Client Name ("Maria")
            var result1 = await service.GetDashboardDataAsync("Maria", string.Empty);

            // Assert 1
            result1.Ordens.Should().HaveCount(2);
            result1.Ordens.All(o => o.Cliente!.Nome == "Maria Santos").Should().BeTrue();
            result1.TotalAbertas.Should().Be(1); // EmAnalise
            result1.FaturamentoPrevisto.Should().Be(200m); // EmAnalise

            // Act 2: Search by Equipment ("MacBook")
            var result2 = await service.GetDashboardDataAsync("MacBook", string.Empty);

            // Assert 2
            result2.Ordens.Should().HaveCount(1);
            result2.Ordens.First().Equipamento.Should().Contain("MacBook");

            // Act 3: Search by Order ID ("4")
            var result3 = await service.GetDashboardDataAsync("4", string.Empty);

            // Assert 3
            result3.Ordens.Should().HaveCount(1);
            result3.Ordens.First().Id.Should().Be(4);
        }

        [Fact]
        public async Task GetDashboardDataAsync_WithStatusFilter_ReturnsFilteredData()
        {
            // Arrange
            using var context = GetDbContext();
            await SeedDataAsync(context);
            var service = new AdminDashboardService(context, Mock.Of<IEstoqueEngine>(), Mock.Of<IResilientCacheService>());

            // Act
            var result = await service.GetDashboardDataAsync(string.Empty, OrdemServicoStateMachine.Concluido);

            // Assert
            result.Ordens.Should().HaveCount(1);
            result.Ordens.First().Status.Should().Be(OrdemServicoStateMachine.Concluido);

            result.TotalAbertas.Should().Be(0); // Only Concluido, so 0 Abertas
            result.EquipamentosProntos.Should().Be(1);
            result.FaturamentoPrevisto.Should().Be(500m);

            result.ChartLabels.Should().BeEquivalentTo(new[] { OrdemServicoStateMachine.Concluido });
            result.ChartData.Should().BeEquivalentTo(new[] { 1 });
        }

        [Fact]
        public async Task GetDashboardDataAsync_ComAliasesLegados_NormalizaMetricasGraficoEFiltro()
        {
            using var context = GetDbContext();
            var cliente = new Cliente { Id = 10, Nome = "Cliente Legado", Cpf = "99999999999", Telefone = "43999999999" };
            context.Clientes.Add(cliente);
            context.OrdensServico.AddRange(
                new OrdemServico { Id = 101, ClienteId = 10, Equipamento = "Eq1", ProblemaRelatado = "P1", Status = "Aguardando Aprovação", ValorOrcamento = 150m, DataEntrada = DateTime.UtcNow.AddDays(-3) },
                new OrdemServico { Id = 102, ClienteId = 10, Equipamento = "Eq2", ProblemaRelatado = "P2", Status = OrdemServicoStateMachine.ProntoParaRetirada, ValorOrcamento = 400m, DataEntrada = DateTime.UtcNow.AddDays(-2) },
                new OrdemServico { Id = 103, ClienteId = 10, Equipamento = "Eq3", ProblemaRelatado = "P3", Status = OrdemServicoStateMachine.Concluido, ValorOrcamento = 250m, DataEntrada = DateTime.UtcNow.AddDays(-1) },
                new OrdemServico { Id = 104, ClienteId = 10, Equipamento = "Eq4", ProblemaRelatado = "P4", Status = OrdemServicoStateMachine.EntregueCurto, ValorOrcamento = 900m, DataEntrada = DateTime.UtcNow }
            );
            await context.SaveChangesAsync();

            var service = new AdminDashboardService(context, Mock.Of<IEstoqueEngine>(), Mock.Of<IResilientCacheService>());

            var full = await service.GetDashboardDataAsync(string.Empty, string.Empty);

            full.TotalAbertas.Should().Be(1); // apenas Aguardando Aprovação
            full.EquipamentosProntos.Should().Be(2); // Pronto para Retirada + Concluído
            full.FaturamentoPrevisto.Should().Be(800m); // 150 + 400 + 250 (Entregue excluído)
            full.ChartLabels.Should().BeEquivalentTo(new[]
            {
                OrdemServicoStateMachine.AguardandoAprovacao,
                OrdemServicoStateMachine.Concluido,
                OrdemServicoStateMachine.Entregue
            });

            var idxConcluido = full.ChartLabels.IndexOf(OrdemServicoStateMachine.Concluido);
            full.ChartData[idxConcluido].Should().Be(2);

            var filtroConcluido = await service.GetDashboardDataAsync(string.Empty, OrdemServicoStateMachine.Concluido);
            filtroConcluido.Ordens.Select(o => o.Id).Should().BeEquivalentTo(new[] { 102, 103 });
        }

        [Fact]
        public async Task InvalidarCacheAsync_RemoveChavesDeAgregacaoDoDashboard()
        {
            using var context = GetDbContext();
            var cacheMock = new Mock<IResilientCacheService>();
            var service = new AdminDashboardService(context, Mock.Of<IEstoqueEngine>(), cacheMock.Object);

            await service.InvalidarCacheAsync();

            cacheMock.Verify(c => c.RemoveAsync("AdminDashboard_StatusGroup"), Times.Once);
            cacheMock.Verify(c => c.RemoveAsync("AdminDashboard_TotalOrdens"), Times.Once);
        }

        [Fact]
        public async Task GetDashboardDataAsync_ComBuscaPorNumeroSerieEEspacos_RetornaOrdemEUsaCacheQuandoApenasEspacos()
        {
            using var context = GetDbContext();
            await SeedDataAsync(context);
            var cacheMock = new Mock<IResilientCacheService>();
            cacheMock.SetupGet(c => c.IsAvailable).Returns(true);

            var service = new AdminDashboardService(context, Mock.Of<IEstoqueEngine>(), cacheMock.Object);

            var resultadoPorSerial = await service.GetDashboardDataAsync("  SN-DELL-9981  ", string.Empty);

            resultadoPorSerial.Ordens.Should().ContainSingle(o => o.Id == 1);
            resultadoPorSerial.TotalAbertas.Should().Be(1);

            var resultadoApenasEspacos = await service.GetDashboardDataAsync("   ", "   ");

            resultadoApenasEspacos.Ordens.Should().HaveCount(5);
            cacheMock.Verify(c => c.GetAsync<List<StatusGroupDto>>("AdminDashboard_StatusGroup"), Times.Once);
        }
    }
}
