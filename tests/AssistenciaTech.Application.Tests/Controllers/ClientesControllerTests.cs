using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AssistenciaTech.Controllers;
using AssistenciaTech.Data;
using AssistenciaTech.Models;
using AssistenciaTech.DTOs;
using AssistenciaTech.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace AssistenciaTech.Application.Tests.Controllers
{
    // Custom DbContext to simulate DbUpdateConcurrencyException
    public class ConcurrencyAppDbContext : AppDbContext
    {
        public bool ThrowConcurrencyException { get; set; } = false;
        public bool RemoveEntityOnException { get; set; } = false;

        public ConcurrencyAppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (ThrowConcurrencyException)
            {
                if (RemoveEntityOnException)
                {
                    var entity = ChangeTracker.Entries<Cliente>().FirstOrDefault(e => e.State == EntityState.Modified);
                    if (entity != null)
                    {
                        entity.State = EntityState.Detached;
                        var cliente = Set<Cliente>().Local.FirstOrDefault(c => c.Id == entity.Entity.Id) ??
                                      Set<Cliente>().FirstOrDefault(c => c.Id == entity.Entity.Id);

                        if (cliente != null)
                        {
                            Set<Cliente>().Remove(cliente);
                            base.SaveChanges();
                        }
                    }
                    else
                    {
                        var pecaEntity = ChangeTracker.Entries<Peca>().FirstOrDefault(e => e.State == EntityState.Modified);
                        if (pecaEntity != null)
                        {
                            pecaEntity.State = EntityState.Detached;
                            var peca = Set<Peca>().Local.FirstOrDefault(p => p.Id == pecaEntity.Entity.Id) ??
                                          Set<Peca>().FirstOrDefault(p => p.Id == pecaEntity.Entity.Id);

                            if (peca != null)
                            {
                                Set<Peca>().Remove(peca);
                                base.SaveChanges();
                            }
                        }
                    }
                }
                throw new DbUpdateConcurrencyException("Simulated concurrency exception");
            }
            return base.SaveChangesAsync(cancellationToken);
        }
    }

    public class ClientesControllerTests : IDisposable
    {
        private readonly AppDbContext _context;
        private readonly ClientesController _controller;
        private readonly DbContextOptions<AppDbContext> _options;
        private readonly Mock<IMensageriaEngine> _mensageriaMock;

        public ClientesControllerTests()
        {
            _options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            _context = new AppDbContext(_options);
            _mensageriaMock = new Mock<IMensageriaEngine>();
            _mensageriaMock
                .Setup(m => m.GerarLinkVinculoAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync("https://t.me/TechOSaviso_bot?start=token-falso");
            _controller = new ClientesController(_context, _mensageriaMock.Object);
        }

        [Fact]
        public async Task Index_ShouldReturnViewWithClientesList()
        {
            // Arrange
            _context.Clientes.Add(new Cliente { Nome = "Cliente 1", Cpf = "11111111111", Telefone = "11999999999", Email = "cliente1@teste.com" });
            _context.Clientes.Add(new Cliente { Nome = "Cliente 2", Cpf = "22222222222", Telefone = "11888888888", Email = "cliente2@teste.com" });
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Index();

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            var model = viewResult.Model.Should().BeAssignableTo<IEnumerable<Cliente>>().Subject;
            model.Should().HaveCount(2);
        }

        [Fact]
        public void Create_Get_ShouldReturnView()
        {
            // Act
            var result = _controller.Create();

            // Assert
            result.Should().BeOfType<ViewResult>();
        }

        [Fact]
        public async Task Create_Post_ValidModel_ShouldAddClienteAndRedirectToIndex()
        {
            // Arrange
            var novoCliente = new Cliente
            {
                Nome = "Novo Cliente",
                Cpf = "33333333333",
                Telefone = "11777777777",
                Email = "novo@teste.com"
            };

            // Act
            var result = await _controller.Create(new ClienteCreateDto { Nome = novoCliente.Nome, Cpf = novoCliente.Cpf, Telefone = novoCliente.Telefone, Email = novoCliente.Email });

            // Assert
            var redirectToActionResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectToActionResult.ActionName.Should().Be("Index");

            var clienteInDb = await _context.Clientes.FirstOrDefaultAsync(c => c.Cpf == "33333333333");
            clienteInDb.Should().NotBeNull();
            clienteInDb.Nome.Should().Be("Novo Cliente");
        }

        [Fact]
        public async Task Create_Post_ComSenha_DeveSalvarHashESenhaEmTextoClaroNaoDeveSerPersistida()
        {
            // Arrange
            var dto = new ClienteCreateDto { Nome = "Cliente Com Senha", Cpf = "44444444444", Telefone = "11777777777", Email = "comsenha@teste.com", Senha = "senha123" };

            // Act
            var result = await _controller.Create(dto);

            // Assert
            result.Should().BeOfType<RedirectToActionResult>();

            var clienteInDb = await _context.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Cpf == "44444444444");
            clienteInDb.Should().NotBeNull();
            clienteInDb!.SenhaHash.Should().NotBeNullOrWhiteSpace();
            clienteInDb.SenhaHash.Should().NotContain("senha123");

            var hasher = new PasswordHasher<Cliente>();
            hasher.VerifyHashedPassword(clienteInDb, clienteInDb.SenhaHash!, "senha123")
                .Should().Be(PasswordVerificationResult.Success);
        }

        [Fact]
        public async Task Create_Post_SemSenha_DeveSalvarClienteComSenhaHashNulo()
        {
            // Arrange - Senha opcional no cadastro; sem ela o cliente não entra na área do cliente
            var dto = new ClienteCreateDto { Nome = "Cliente Sem Senha", Cpf = "55555555555", Telefone = "11777777777", Email = "semsenha@teste.com" };

            // Act
            var result = await _controller.Create(dto);

            // Assert
            result.Should().BeOfType<RedirectToActionResult>();

            var clienteInDb = await _context.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Cpf == "55555555555");
            clienteInDb.Should().NotBeNull();
            clienteInDb!.SenhaHash.Should().BeNull();
        }

        [Fact]
        public async Task Create_Post_InvalidModel_ShouldReturnViewWithModel_AndNotSaveToDb()
        {
            // Arrange
            var clienteInvalido = new Cliente
            {
                Cpf = "33333333333",
                Telefone = "11777777777",
                Email = "novo@teste.com"
            };
            _controller.ModelState.AddModelError("Nome", "O nome é obrigatório.");

            // Act
            var result = await _controller.Create(new ClienteCreateDto { Nome = clienteInvalido.Nome, Cpf = clienteInvalido.Cpf, Telefone = clienteInvalido.Telefone, Email = clienteInvalido.Email });

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            viewResult.Model.Should().BeEquivalentTo(new ClienteCreateDto { Nome = clienteInvalido.Nome, Cpf = clienteInvalido.Cpf, Telefone = clienteInvalido.Telefone, Email = clienteInvalido.Email });

            var clientesInDb = await _context.Clientes.ToListAsync();
            clientesInDb.Should().BeEmpty();
        }

        [Fact]
        public async Task Edit_Get_NullId_ShouldReturnNotFound()
        {
            // Act
            var result = await _controller.Edit((int?)null);

            // Assert
            result.Should().BeOfType<NotFoundResult>();
        }

        [Fact]
        public async Task Edit_Get_InvalidId_ShouldReturnNotFound()
        {
            // Act
            var result = await _controller.Edit(999);

            // Assert
            result.Should().BeOfType<NotFoundResult>();
        }

        [Fact]
        public async Task Edit_Get_ValidId_ShouldReturnViewWithCliente()
        {
            // Arrange
            var cliente = new Cliente { Nome = "Cliente Teste", Cpf = "11111111111", Telefone = "11999999999" };
            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Edit(cliente.Id);

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            var model = viewResult.Model.Should().BeOfType<ClienteUpdateDto>().Subject;
            model.Id.Should().Be(cliente.Id);
            model.Nome.Should().Be("Cliente Teste");
            viewResult.ViewData["TelegramLink"].Should().Be("https://t.me/TechOSaviso_bot?start=token-falso");
        }

        [Fact]
        public async Task Edit_Post_IdMismatch_ShouldReturnNotFound()
        {
            // Arrange
            var cliente = new Cliente { Id = 1, Nome = "Cliente" };

            // Act
            var result = await _controller.Edit(2, new ClienteUpdateDto { Id = cliente.Id, Nome = cliente.Nome, Cpf = cliente.Cpf, Telefone = cliente.Telefone, Email = cliente.Email });

            // Assert
            result.Should().BeOfType<NotFoundResult>();
        }

        [Fact]
        public async Task Edit_Post_InvalidModel_ShouldReturnViewWithModel()
        {
            // Arrange
            var cliente = new Cliente { Id = 1, Nome = "Cliente" };
            _controller.ModelState.AddModelError("Cpf", "CPF é obrigatório");

            // Act
            var clienteDto = new ClienteUpdateDto { Id = cliente.Id, Nome = cliente.Nome, Cpf = cliente.Cpf, Telefone = cliente.Telefone, Email = cliente.Email };
            var result = await _controller.Edit(1, new ClienteUpdateDto { Id = clienteDto.Id, Nome = clienteDto.Nome, Cpf = clienteDto.Cpf, Telefone = clienteDto.Telefone, Email = clienteDto.Email });

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            viewResult.Model.Should().BeEquivalentTo(cliente, options => options.ExcludingMissingMembers());
        }

        [Fact]
        public async Task Edit_Post_ValidModel_ShouldUpdateClienteAndRedirectToIndex()
        {
            // Arrange
            var cliente = new Cliente { Nome = "Nome Antigo", Cpf = "11111111111", Telefone = "11999999999" };
            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            var clienteAtualizado = new Cliente
            {
                Id = cliente.Id,
                Nome = "Nome Novo",
                Cpf = "11111111111",
                Telefone = "11888888888",
                Email = "novo@teste.com"
            };

            // Act
            var result = await _controller.Edit(cliente.Id, new ClienteUpdateDto { Id = clienteAtualizado.Id, Nome = clienteAtualizado.Nome, Cpf = clienteAtualizado.Cpf, Telefone = clienteAtualizado.Telefone, Email = clienteAtualizado.Email });

            // Assert
            var redirectToActionResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectToActionResult.ActionName.Should().Be("Index");

            var clienteInDb = await _context.Clientes.FindAsync(cliente.Id);
            clienteInDb.Should().NotBeNull();
            clienteInDb.Nome.Should().Be("Nome Novo");
            clienteInDb.Telefone.Should().Be("11888888888");
        }

        [Fact]
        public async Task Edit_Post_ComNovaSenha_DeveAtualizarHashESenhaAntigaDeveDeixarDeFuncionar()
        {
            // Arrange
            var hasher = new PasswordHasher<Cliente>();
            var cliente = new Cliente { Nome = "Cliente", Cpf = "66666666666", Telefone = "11999999999" };
            cliente.SenhaHash = hasher.HashPassword(cliente, "senha-antiga");
            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Edit(cliente.Id, new ClienteUpdateDto { Id = cliente.Id, Nome = "Cliente", Cpf = "66666666666", Telefone = "11999999999", Senha = "senha-nova" });

            // Assert
            result.Should().BeOfType<RedirectToActionResult>();

            var clienteInDb = await _context.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cliente.Id);
            clienteInDb.Should().NotBeNull();
            hasher.VerifyHashedPassword(clienteInDb!, clienteInDb!.SenhaHash!, "senha-nova")
                .Should().Be(PasswordVerificationResult.Success);
            hasher.VerifyHashedPassword(clienteInDb, clienteInDb.SenhaHash!, "senha-antiga")
                .Should().Be(PasswordVerificationResult.Failed);
        }

        [Fact]
        public async Task Edit_Post_SemSenha_DeveManterHashAtual()
        {
            // Arrange
            var hasher = new PasswordHasher<Cliente>();
            var cliente = new Cliente { Nome = "Cliente", Cpf = "77777777777", Telefone = "11999999999" };
            cliente.SenhaHash = hasher.HashPassword(cliente, "senha-atual");
            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
            var hashAntes = cliente.SenhaHash;

            // Act - Edição sem preencher a senha
            var result = await _controller.Edit(cliente.Id, new ClienteUpdateDto { Id = cliente.Id, Nome = "Cliente Renomeado", Cpf = "77777777777", Telefone = "11999999999" });

            // Assert
            result.Should().BeOfType<RedirectToActionResult>();

            var clienteInDb = await _context.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == cliente.Id);
            clienteInDb.Should().NotBeNull();
            clienteInDb!.SenhaHash.Should().Be(hashAntes);
            hasher.VerifyHashedPassword(clienteInDb, clienteInDb.SenhaHash!, "senha-atual")
                .Should().Be(PasswordVerificationResult.Success);
        }

        [Fact]
        public async Task Edit_Post_ConcurrencyException_ClienteDeleted_ShouldReturnNotFound()
        {
            // Arrange
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            using var concurrencyContext = new ConcurrencyAppDbContext(options);
            using var controller = new ClientesController(concurrencyContext, _mensageriaMock.Object);

            var cliente = new Cliente { Nome = "Old", Cpf = "111", Telefone = "111" };
            concurrencyContext.Clientes.Add(cliente);
            await concurrencyContext.SaveChangesAsync();
            concurrencyContext.ChangeTracker.Clear();

            var clienteAtualizado = new Cliente { Id = cliente.Id, Nome = "Nome Novo", Cpf = "111", Telefone = "111" };
            concurrencyContext.ThrowConcurrencyException = true;
            concurrencyContext.RemoveEntityOnException = true;

            // Act
            var result = await controller.Edit(cliente.Id, new ClienteUpdateDto { Id = clienteAtualizado.Id, Nome = clienteAtualizado.Nome, Cpf = clienteAtualizado.Cpf, Telefone = clienteAtualizado.Telefone, Email = clienteAtualizado.Email });

            // Assert
            result.Should().BeOfType<NotFoundResult>();
        }

        [Fact]
        public async Task Edit_Post_ConcurrencyException_ClienteExists_ShouldThrow()
        {
            // Arrange
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            using var concurrencyContext = new ConcurrencyAppDbContext(options);
            using var controller = new ClientesController(concurrencyContext, _mensageriaMock.Object);

            var cliente = new Cliente { Nome = "Old", Cpf = "111", Telefone = "111" };
            concurrencyContext.Clientes.Add(cliente);
            await concurrencyContext.SaveChangesAsync();
            concurrencyContext.ChangeTracker.Clear();

            var clienteAtualizado = new Cliente { Id = cliente.Id, Nome = "Nome Novo", Cpf = "111", Telefone = "111" };
            concurrencyContext.ThrowConcurrencyException = true;
            concurrencyContext.RemoveEntityOnException = false; // Entity still exists

            // Act & Assert
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => controller.Edit(cliente.Id, new ClienteUpdateDto { Id = clienteAtualizado.Id, Nome = clienteAtualizado.Nome, Cpf = clienteAtualizado.Cpf, Telefone = clienteAtualizado.Telefone, Email = clienteAtualizado.Email }));
        }

        [Fact]
        public async Task Delete_Post_ValidId_NoOrdensServico_ShouldRemoveClienteAndRedirect()
        {
            // Arrange
            var cliente = new Cliente { Nome = "Cliente Teste", Cpf = "11111111111", Telefone = "11999999999" };
            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Delete(cliente.Id);

            // Assert
            var redirectToActionResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectToActionResult.ActionName.Should().Be("Index");

            var clienteInDb = await _context.Clientes.FindAsync(cliente.Id);
            clienteInDb.Should().BeNull();
        }

        [Fact]
        public async Task Delete_Post_ValidId_HasOrdensServico_ShouldNotRemoveAndRedirectWithError()
        {
            // Arrange
            var cliente = new Cliente { Nome = "Cliente Teste", Cpf = "11111111111", Telefone = "11999999999" };
            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();

            var os = new OrdemServico { ClienteId = cliente.Id, ProblemaRelatado = "Problema" };
            _context.OrdensServico.Add(os);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Delete(cliente.Id);

            // Assert
            var redirectToActionResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectToActionResult.ActionName.Should().Be("Index");
            redirectToActionResult.RouteValues.Should().ContainKey("erro");
            redirectToActionResult.RouteValues["erro"].ToString().Should().Contain("Não é possível excluir um cliente com Ordens de Serviço associadas.");

            var clienteInDb = await _context.Clientes.FindAsync(cliente.Id);
            clienteInDb.Should().NotBeNull();
        }

        public void Dispose()
        {
            _context.Database.EnsureDeleted();
            _context.Dispose();
            _controller.Dispose();
        }
    }
}
