using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using AssistenciaTech.Controllers;
using AssistenciaTech.Data;
using AssistenciaTech.Models;
using AssistenciaTech.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;

namespace AssistenciaTech.Application.Tests.Controllers
{
    public class AccountControllerTests : IDisposable
    {
        private readonly AppDbContext _context;
        private readonly Mock<IConfiguration> _mockConfig;
        private readonly Mock<IAreaClienteEngine> _mockAreaClienteEngine;
        private readonly AccountController _controller;
        private readonly Mock<IAuthenticationService> _mockAuthService;

        public AccountControllerTests()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            _context = new AppDbContext(options);
            _mockConfig = new Mock<IConfiguration>();
            _mockAreaClienteEngine = new Mock<IAreaClienteEngine>();

            var mockHttpContext = new Mock<HttpContext>();
            _mockAuthService = new Mock<IAuthenticationService>();

            _mockAuthService
                .Setup(x => x.SignInAsync(It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<AuthenticationProperties>()))
                .Returns(Task.CompletedTask);

            _mockAuthService
                .Setup(x => x.SignOutAsync(It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<AuthenticationProperties>()))
                .Returns(Task.CompletedTask);

            mockHttpContext.Setup(c => c.RequestServices.GetService(typeof(IAuthenticationService)))
                .Returns(_mockAuthService.Object);


            var mockUrlHelper = new Mock<IUrlHelper>();
            mockUrlHelper.Setup(x => x.IsLocalUrl(It.IsAny<string>())).Returns(false);

            _controller = new AccountController(_mockConfig.Object, _context, _mockAreaClienteEngine.Object)
            {
                ControllerContext = new ControllerContext
                {
                    HttpContext = mockHttpContext.Object
                },
                Url = mockUrlHelper.Object,
                TempData = new TempDataDictionary(mockHttpContext.Object, new Mock<ITempDataProvider>().Object)
            };
        }

        [Fact]
        public async Task Login_ReturnsRedirectToActionResult_WhenCredentialsAreValid()
        {
            // Arrange
            var hasher = new PasswordHasher<Usuario>();
            var user = new Usuario
            {
                Username = "admin",
                Role = "Administrador"
            };
            user.PasswordHash = hasher.HashPassword(user, "senha123");

            _context.Usuarios.Add(user);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Login("admin", "senha123");

            // Assert
            var redirectResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectResult.ActionName.Should().Be("Index");
            redirectResult.ControllerName.Should().Be("Admin");
        }

        [Fact]
        public async Task Login_ComUsuarioTecnico_DeveEmitirRoleTecnicoNoSignIn()
        {
            // Arrange
            var hasher = new PasswordHasher<Usuario>();
            var user = new Usuario
            {
                Username = "tecnico",
                Role = "Técnico"
            };
            user.PasswordHash = hasher.HashPassword(user, "senha123");

            _context.Usuarios.Add(user);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            ClaimsPrincipal? principalCapturado = null;
            _mockAuthService
                .Setup(x => x.SignInAsync(It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<AuthenticationProperties>()))
                .Callback<HttpContext, string, ClaimsPrincipal, AuthenticationProperties>((_, _, principal, _) => principalCapturado = principal)
                .Returns(Task.CompletedTask);

            // Act
            var result = await _controller.Login("tecnico", "senha123");

            // Assert
            result.Should().BeOfType<RedirectToActionResult>();
            principalCapturado.Should().NotBeNull();
            principalCapturado!.FindFirst(ClaimTypes.Role)?.Value.Should().Be("Técnico");
            principalCapturado.IsInRole("Administrador").Should().BeFalse();
        }

        [Fact]
        public void Login_ReturnsRedirectToActionResult_WhenUserIsAlreadyAuthenticated()
        {
            // Arrange
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, "testuser"),
                new Claim(ClaimTypes.Role, "Administrador")
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var mockHttpContext = new Mock<HttpContext>();
            mockHttpContext.Setup(c => c.User).Returns(principal);
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = mockHttpContext.Object
            };

            // Act
            var result = _controller.Login();

            // Assert
            var redirectResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectResult.ActionName.Should().Be("Index");
            redirectResult.ControllerName.Should().Be("Admin");
        }

        [Fact]
        public void Login_ReturnsViewResult_WhenUserIsNotAuthenticated()
        {
            // Arrange
            var mockHttpContext = new Mock<HttpContext>();
            mockHttpContext.Setup(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity()));
            _controller.ControllerContext = new ControllerContext
            {
                HttpContext = mockHttpContext.Object
            };

            var returnUrl = "/some/path";

            // Act
            var result = _controller.Login(returnUrl);

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            _controller.ViewData["ReturnUrl"].Should().Be(returnUrl);
        }

        [Fact]
        public async Task Login_ReturnsViewResultWithError_WhenCredentialsAreInvalid()
        {
            // Arrange
            var hasher = new PasswordHasher<Usuario>();
            var user = new Usuario
            {
                Username = "admin",
                Role = "Administrador"
            };
            user.PasswordHash = hasher.HashPassword(user, "senha123");

            _context.Usuarios.Add(user);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            // Act
            var result = await _controller.Login("admin", "senhaErrada");

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            ((string)_controller.ViewBag.Error).Should().Be("Usuário ou senha incorretos. Acesso negado.");
        }

        [Fact]
        public void NeonCallback_ReturnsViewResult()
        {
            // Act
            var result = _controller.NeonCallback();

            // Assert
            var viewResult = result.Should().BeOfType<ViewResult>().Subject;
            viewResult.ViewName.Should().BeNull();
            viewResult.ViewData.Should().NotBeNull();
        }

        [Fact]
        public async Task Logout_CallsSignOutAsyncAndRedirectsToHomeIndex()
        {
            // Act
            var result = await _controller.Logout();

            // Assert
            _mockAuthService.Verify(x => x.SignOutAsync(It.IsAny<HttpContext>(), CookieAuthenticationDefaults.AuthenticationScheme, It.IsAny<AuthenticationProperties>()), Times.Once);
            var redirectResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectResult.ActionName.Should().Be("Index");
            redirectResult.ControllerName.Should().Be("Home");
        }

        [Fact]
        public async Task Login_ReturnsRedirectResult_WhenCredentialsAreValidAndReturnUrlIsLocal()
        {
            // Arrange
            var hasher = new PasswordHasher<Usuario>();
            var user = new Usuario
            {
                Username = "admin",
                Role = "Administrador"
            };
            user.PasswordHash = hasher.HashPassword(user, "senha123");

            _context.Usuarios.Add(user);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            var returnUrl = "/Admin/Create";
            var mockUrlHelper = Mock.Get(_controller.Url);
            mockUrlHelper.Setup(x => x.IsLocalUrl(returnUrl)).Returns(true);

            // Act
            var result = await _controller.Login("admin", "senha123", returnUrl);

            // Assert
            var redirectResult = result.Should().BeOfType<RedirectResult>().Subject;
            redirectResult.Url.Should().Be(returnUrl);
        }

        [Fact]
        public async Task Login_ReturnsRedirectToActionResult_WhenCredentialsAreValidAndReturnUrlIsNotLocal()
        {
            // Arrange
            var hasher = new PasswordHasher<Usuario>();
            var user = new Usuario
            {
                Username = "admin",
                Role = "Administrador"
            };
            user.PasswordHash = hasher.HashPassword(user, "senha123");

            _context.Usuarios.Add(user);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            var returnUrl = "http://malicious-site.com";
            var mockUrlHelper = Mock.Get(_controller.Url);
            mockUrlHelper.Setup(x => x.IsLocalUrl(returnUrl)).Returns(false);

            // Act
            var result = await _controller.Login("admin", "senha123", returnUrl);

            // Assert
            var redirectResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectResult.ActionName.Should().Be("Index");
            redirectResult.ControllerName.Should().Be("Admin");
        }

        [Fact]
        public void LoginCliente_Get_WhenNotAuthenticated_ReturnsViewResult()
        {
            // Act
            var result = _controller.LoginCliente();

            // Assert
            result.Should().BeOfType<ViewResult>();
        }

        [Fact]
        public void LoginCliente_Get_WhenAuthenticatedAsCliente_RedirectsToMeusEquipamentos()
        {
            // Arrange
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, "Maria"),
                new Claim(ClaimTypes.Role, "Cliente")
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var mockHttpContext = new Mock<HttpContext>();
            mockHttpContext.Setup(c => c.User).Returns(principal);

            var controller = new AccountController(_mockConfig.Object, _context, _mockAreaClienteEngine.Object)
            {
                ControllerContext = new ControllerContext { HttpContext = mockHttpContext.Object }
            };

            // Act
            var result = controller.LoginCliente();

            // Assert
            var redirectResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectResult.ActionName.Should().Be("MeusEquipamentos");
            redirectResult.ControllerName.Should().Be("Consulta");
        }

        [Fact]
        public async Task LoginCliente_Post_WhenEmailIsEmpty_ReturnsViewResultWithModelError()
        {
            // Arrange
            _mockAreaClienteEngine.Setup(x => x.AutenticarClientePorEmailAsync("", It.IsAny<string>()))
                .ReturnsAsync(ClienteAuthResult.Falha("Informe seu e-mail cadastrado."));

            // Act
            var result = await _controller.LoginClientePost("", "senha123");

            // Assert
            result.Should().BeOfType<ViewResult>();
            _controller.ModelState.IsValid.Should().BeFalse();
        }

        [Fact]
        public async Task LoginCliente_Post_WhenClienteNotFound_ReturnsViewResultWithModelError()
        {
            // Arrange
            _mockAreaClienteEngine.Setup(x => x.AutenticarClientePorEmailAsync("naoexiste@email.com", It.IsAny<string>()))
                .ReturnsAsync(ClienteAuthResult.Falha("E-mail ou senha inválidos."));

            // Act
            var result = await _controller.LoginClientePost("naoexiste@email.com", "senha123");

            // Assert
            result.Should().BeOfType<ViewResult>();
            _controller.ModelState.IsValid.Should().BeFalse();
        }

        [Fact]
        public async Task LoginCliente_Post_WhenSenhaIncorreta_ReturnsViewResultWithModelError_AndPassesSenhaToEngine()
        {
            // Arrange - A senha informada no form precisa chegar ao engine (não só o e-mail)
            _mockAreaClienteEngine.Setup(x => x.AutenticarClientePorEmailAsync("carlos@email.com", "senha-errada"))
                .ReturnsAsync(ClienteAuthResult.Falha("E-mail ou senha inválidos."));

            // Act
            var result = await _controller.LoginClientePost("carlos@email.com", "senha-errada");

            // Assert
            result.Should().BeOfType<ViewResult>();
            _controller.ModelState.IsValid.Should().BeFalse();
            _mockAreaClienteEngine.Verify(x => x.AutenticarClientePorEmailAsync("carlos@email.com", "senha-errada"), Times.Once);
        }

        [Fact]
        public async Task LoginCliente_Post_WhenClienteExists_SignsInAndRedirectsToMeusEquipamentos()
        {
            // Arrange
            var cliente = new Cliente
            {
                Nome = "Carlos da Silva",
                Cpf = "12345678900",
                Telefone = "43999999999",
                Email = "carlos@email.com"
            };
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, cliente.Nome),
                new Claim(ClaimTypes.Email, cliente.Email),
                new Claim(ClaimTypes.Role, "Cliente")
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            _mockAreaClienteEngine.Setup(x => x.AutenticarClientePorEmailAsync("carlos@email.com", "senha123"))
                .ReturnsAsync(ClienteAuthResult.Ok(cliente, principal));

            // Act
            var result = await _controller.LoginClientePost("carlos@email.com", "senha123");

            // Assert
            var redirectResult = result.Should().BeOfType<RedirectToActionResult>().Subject;
            redirectResult.ActionName.Should().Be("MeusEquipamentos");
            redirectResult.ControllerName.Should().Be("Consulta");

            _mockAuthService.Verify(
                x => x.SignInAsync(It.IsAny<HttpContext>(), CookieAuthenticationDefaults.AuthenticationScheme, It.IsAny<ClaimsPrincipal>(), It.IsAny<AuthenticationProperties>()),
                Times.Once);
        }

        public void Dispose()
        {
            _context.Database.EnsureDeleted();
            _context.Dispose();
            _controller.Dispose();
        }
    }
}
