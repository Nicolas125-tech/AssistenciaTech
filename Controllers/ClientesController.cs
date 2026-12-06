using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AssistenciaTech.Data;
using AssistenciaTech.Models;
using AssistenciaTech.DTOs;
using AssistenciaTech.Services;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace AssistenciaTech.Controllers
{
    [Authorize(Roles = "Administrador")]
    public class ClientesController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IMensageriaEngine _mensageria;
        private readonly PasswordHasher<Cliente> _passwordHasher = new PasswordHasher<Cliente>();

        public ClientesController(AppDbContext context, IMensageriaEngine mensageria)
        {
            _context = context;
            _mensageria = mensageria;
        }

        // GET: Clientes
        public async Task<IActionResult> Index()
        {
            return View(await _context.Clientes.AsNoTracking().ToListAsync());
        }

        // GET: Clientes/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: Clientes/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ClienteCreateDto clienteDto)
        {
            if (ModelState.IsValid)
            {
                var cliente = new Cliente
                {
                    Nome = clienteDto.Nome,
                    Cpf = clienteDto.Cpf,
                    Telefone = clienteDto.Telefone,
                    Email = clienteDto.Email,
                    TelegramChatId = clienteDto.TelegramChatId
                };
                // A senha em texto claro nunca é persistida: só o hash vai para o banco.
                // Sem senha informada, o cliente fica sem SenhaHash e não consegue entrar
                // na área do cliente até que o administrador defina uma.
                if (!string.IsNullOrWhiteSpace(clienteDto.Senha))
                {
                    cliente.SenhaHash = _passwordHasher.HashPassword(cliente, clienteDto.Senha);
                }
                _context.Add(cliente);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(clienteDto);
        }

        // GET: Clientes/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var cliente = await _context.Clientes.FindAsync(id);
            if (cliente == null) return NotFound();

            var clienteDto = new ClienteUpdateDto
            {
                Id = cliente.Id,
                Nome = cliente.Nome,
                Cpf = cliente.Cpf,
                Telefone = cliente.Telefone,
                Email = cliente.Email,
                TelegramChatId = cliente.TelegramChatId
            };

            ViewBag.TelegramLink = await _mensageria.GerarLinkVinculoAsync(cliente.Id);

            return View(clienteDto);
        }

        // POST: Clientes/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ClienteUpdateDto clienteDto)
        {
            if (id != clienteDto.Id) return NotFound();

            if (ModelState.IsValid)
            {
                try
                {
                    var clienteExistente = await _context.Clientes.FindAsync(id);
                    if (clienteExistente == null) return NotFound();

                    clienteExistente.Nome = clienteDto.Nome;
                    clienteExistente.Cpf = clienteDto.Cpf;
                    clienteExistente.Telefone = clienteDto.Telefone;
                    clienteExistente.Email = clienteDto.Email;

                    // Só atualiza o Chat ID se vier preenchido do form, para evitar que um clique em Salvar 
                    // sem querer apague o ID que o Webhook acabou de salvar nos bastidores.
                    if (clienteDto.TelegramChatId != null)
                    {
                        clienteExistente.TelegramChatId = clienteDto.TelegramChatId;
                    }

                    // Só atualiza a senha quando uma nova é informada; em branco, mantém a atual.
                    if (!string.IsNullOrWhiteSpace(clienteDto.Senha))
                    {
                        clienteExistente.SenhaHash = _passwordHasher.HashPassword(clienteExistente, clienteDto.Senha);
                    }

                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!ClienteExists(clienteDto.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            return View(clienteDto);
        }

        // POST: Clientes/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var cliente = await _context.Clientes.FindAsync(id);
            if (cliente != null)
            {
                // Verifica se o cliente tem OS associadas
                var temOS = await _context.OrdensServico.AnyAsync(o => o.ClienteId == id);
                if (temOS)
                {
                    // Pode tratar como preferir, ex: retornar erro
                    return RedirectToAction(nameof(Index), new { erro = "Não é possível excluir um cliente com Ordens de Serviço associadas." });
                }

                _context.Clientes.Remove(cliente);
                await _context.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Index));
        }

        private bool ClienteExists(int id)
        {
            return _context.Clientes.Any(e => e.Id == id);
        }
    }
}
