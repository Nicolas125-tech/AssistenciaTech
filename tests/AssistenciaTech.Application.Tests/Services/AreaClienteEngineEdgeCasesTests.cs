using System;
using System.Security.Claims;
using System.Threading.Tasks;
using AssistenciaTech.Data;
using AssistenciaTech.Domain.States;
using AssistenciaTech.Models;
using AssistenciaTech.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace AssistenciaTech.Application.Tests.Services
{
    public class AreaClienteEngineEdgeCasesTests
    {
        private AppDbContext GetDbContext(string dbName)
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;

            return new AppDbContext(options);
        }

        [Fact]
        public async Task ConsultarStatusPublicoAsync_ComCpfNulo_DeveRetornarInvalido()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ConsultarStatusPublicoAsync(10, null);

            result.Sucesso.Should().BeFalse();
            result.ParametrosInvalidos.Should().BeTrue();
            result.Mensagem.Should().Contain("preencha o número da OS e o CPF");
        }

        [Fact]
        public async Task ConsultarStatusPublicoAsync_ComCpfSomentePontuacao_DeveRetornarInvalido()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ConsultarStatusPublicoAsync(10, "...---");

            result.Sucesso.Should().BeFalse();
            result.ParametrosInvalidos.Should().BeTrue();
        }

        [Fact]
        public async Task ConsultarStatusPublicoAsync_ComNumeroOSNegativo_DeveRetornarInvalido()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ConsultarStatusPublicoAsync(-5, "12345678901");

            result.Sucesso.Should().BeFalse();
            result.ParametrosInvalidos.Should().BeTrue();
        }

        [Fact]
        public async Task ConsultarStatusPublicoAsync_ComClienteSemCpf_DeveRetornarNaoEncontrado()
        {
            // Ordem sem cliente associado (cliente com Cpf nulo não pode ser persistido:
            // CPF é obrigatório — ver PR #394).
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var os = new OrdemServico { Id = 11, Equipamento = "Notebook", Status = OrdemServicoStateMachine.EmAnalise, DataEntrada = DateTime.UtcNow };
            context.OrdensServico.Add(os);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ConsultarStatusPublicoAsync(11, "12345678901");

            result.Sucesso.Should().BeFalse();
            result.ParametrosInvalidos.Should().BeFalse();
            result.Mensagem.Should().Contain("não encontrada ou CPF inválido");
        }

        [Fact]
        public async Task ConsultarStatusPublicoAsync_ComCpfArmazenadoSemFormatacaoEEntradaFormatada_DeveRetornarOk()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var cliente = new Cliente { Id = 12, Nome = "Igor", Cpf = "12345678901", Telefone = "11988887777" };
            var os = new OrdemServico { Id = 12, Cliente = cliente, Equipamento = "Desktop", Status = OrdemServicoStateMachine.EmReparo, DataEntrada = DateTime.UtcNow };
            context.Clientes.Add(cliente);
            context.OrdensServico.Add(os);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ConsultarStatusPublicoAsync(12, " 123.456.789-01 ");

            result.Sucesso.Should().BeTrue();
            result.Ordem.Should().NotBeNull();
            result.Ordem!.Id.Should().Be(12);
        }

        [Fact]
        public async Task ObterEquipamentosPorEmailAsync_ComEmailComEspacosECaixaAlta_DeveRetornarOrdens()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var cliente = new Cliente { Id = 13, Nome = "Julia", Email = "julia@teste.com" };
            var os = new OrdemServico { Id = 13, Cliente = cliente, DataEntrada = DateTime.UtcNow };
            context.Clientes.Add(cliente);
            context.OrdensServico.Add(os);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var ordens = await engine.ObterEquipamentosPorEmailAsync("  JULIA@TESTE.COM  ");

            ordens.Should().HaveCount(1);
            ordens[0].Id.Should().Be(13);
        }

        [Fact]
        public async Task ObterEquipamentosPorEmailAsync_ComClienteSemOrdens_DeveRetornarListaVazia()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var cliente = new Cliente { Id = 14, Nome = "Karen", Email = "karen@teste.com" };
            context.Clientes.Add(cliente);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var ordens = await engine.ObterEquipamentosPorEmailAsync("karen@teste.com");

            ordens.Should().BeEmpty();
        }

        [Fact]
        public async Task ObterEquipamentosPorEmailAsync_ComDoisClientes_NaoDeveVazarOrdensDeOutroCliente()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var clienteA = new Cliente { Id = 15, Nome = "Lucas", Email = "lucas@teste.com" };
            var clienteB = new Cliente { Id = 16, Nome = "Marina", Email = "marina@teste.com" };
            var osA = new OrdemServico { Id = 15, Cliente = clienteA, DataEntrada = DateTime.UtcNow };
            var osB = new OrdemServico { Id = 16, Cliente = clienteB, DataEntrada = DateTime.UtcNow };
            context.Clientes.AddRange(clienteA, clienteB);
            context.OrdensServico.AddRange(osA, osB);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var ordens = await engine.ObterEquipamentosPorEmailAsync("lucas@teste.com");

            ordens.Should().HaveCount(1);
            ordens[0].Id.Should().Be(15);
        }

        [Fact]
        public async Task ObterDetalhesSegurosAsync_ComEmailVazio_DeveRetornarProibido()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ObterDetalhesSegurosAsync(10, "   ");

            result.Sucesso.Should().BeFalse();
            result.StatusCode.Should().Be(403);
        }

        [Fact]
        public async Task ObterDetalhesSegurosAsync_ComIdInvalido_DeveRetornarNaoEncontrado()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ObterDetalhesSegurosAsync(0, "cliente@teste.com");

            result.Sucesso.Should().BeFalse();
            result.StatusCode.Should().Be(404);
        }

        [Fact]
        public async Task ObterDetalhesSegurosAsync_ComOsSemPecasEEvidencias_DeveRetornarOk()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var cliente = new Cliente { Id = 17, Nome = "Nina", Email = "nina@teste.com" };
            var os = new OrdemServico { Id = 17, Cliente = cliente, DataEntrada = DateTime.UtcNow };
            context.Clientes.Add(cliente);
            context.OrdensServico.Add(os);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.ObterDetalhesSegurosAsync(17, "nina@teste.com");

            result.Sucesso.Should().BeTrue();
            result.StatusCode.Should().Be(200);
            result.Ordem.Should().NotBeNull();
            result.Ordem!.Id.Should().Be(17);
        }

        [Fact]
        public async Task AutenticarClientePorEmailAsync_ComEmailNulo_DeveRetornarFalha()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.AutenticarClientePorEmailAsync(null, "senha123");

            result.Sucesso.Should().BeFalse();
            result.Mensagem.Should().Contain("Informe seu e-mail");
        }

        [Fact]
        public async Task AutenticarClientePorEmailAsync_ComSenhaNula_DeveRetornarFalhaComMensagemGenerica()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var hasher = new PasswordHasher<Cliente>();
            var cliente = new Cliente { Id = 18, Nome = "Otavio", Email = "otavio@teste.com" };
            cliente.SenhaHash = hasher.HashPassword(cliente, "senha123");
            context.Clientes.Add(cliente);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.AutenticarClientePorEmailAsync("otavio@teste.com", null);

            result.Sucesso.Should().BeFalse();
            result.Mensagem.Should().Be("E-mail ou senha inválidos.");
        }

        [Fact]
        public async Task AutenticarClientePorEmailAsync_ComClienteSemSenhaHash_DeveRetornarFalhaComMensagemGenerica()
        {
            using var context = GetDbContext(Guid.NewGuid().ToString());
            var cliente = new Cliente { Id = 19, Nome = "Paula", Email = "paula@teste.com", SenhaHash = null };
            context.Clientes.Add(cliente);
            await context.SaveChangesAsync();

            var engine = new AreaClienteEngine(context, new Mock<ILogger<AreaClienteEngine>>().Object);

            var result = await engine.AutenticarClientePorEmailAsync("paula@teste.com", "senha123");

            result.Sucesso.Should().BeFalse();
            result.Mensagem.Should().Be("E-mail ou senha inválidos.");
        }
    }
}
