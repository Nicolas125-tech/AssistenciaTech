using AssistenciaTech.Data;
using AssistenciaTech.Domain.States;
using AssistenciaTech.Extensions;
using AssistenciaTech.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AssistenciaTech.Services
{
    public class DashboardDto
    {
        public List<OrdemServico> Ordens { get; set; } = new();
        public List<string> ChartLabels { get; set; } = new();
        public List<int> ChartData { get; set; } = new();
        public int TotalAbertas { get; set; }
        public int EquipamentosProntos { get; set; }
        public decimal FaturamentoPrevisto { get; set; }
        public int TotalOrdens { get; set; }
        public int CurrentPage { get; set; }
        public int TotalPages { get; set; }
        public List<AssistenciaTech.Models.Peca> AlertasEstoque { get; set; } = new();
    }

    public interface IAdminDashboardService
    {
        Task<DashboardDto> GetDashboardDataAsync(string? searchString, string? statusFilter, int page = 1, int pageSize = 50);
        Task InvalidarCacheAsync();
    }

    public class StatusGroupDto
    {
        public string? Status { get; set; }
        public int Count { get; set; }
        public decimal TotalValor { get; set; }
    }

    public class AdminDashboardService : IAdminDashboardService
    {
        private readonly AppDbContext _context;
        private readonly IResilientCacheService _cache;
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);
        private const string CacheKeyDashboardMetrics = "AdminDashboard_Metrics";

        private class DashboardCachedData
        {
            public List<StatusGroupDto>? StatusGroups { get; set; }
            public int TotalOrdens { get; set; }
        }

        private readonly IEstoqueEngine _estoqueEngine;

        public AdminDashboardService(AppDbContext context, IEstoqueEngine estoqueEngine, IResilientCacheService cache)
        {
            _context = context;
            _estoqueEngine = estoqueEngine;
            _cache = cache;
        }

        public async Task InvalidarCacheAsync()
        {
            await _cache.RemoveAsync(CacheKeyStatusGroup);
            await _cache.RemoveAsync(CacheKeyTotalOrdens);
        }

        public async Task<DashboardDto> GetDashboardDataAsync(string? searchString, string? statusFilter, int page = 1, int pageSize = 50)
        {
            var termoBusca = searchString?.Trim();
            var filtroStatus = statusFilter?.Trim();

            var query = ApplyFilters(termoBusca, filtroStatus);

            bool hasFilters = !string.IsNullOrWhiteSpace(termoBusca) || !string.IsNullOrWhiteSpace(filtroStatus);

            var (statusGroupDb, totalOrdens) = await GetStatusGroupDataAsync(query, hasFilters);

            int totalPages = (int)Math.Ceiling(totalOrdens / (double)pageSize);

            var ordensOrdenadas = await GetPagedOrdersAsync(query, page, pageSize);

            var metrics = CalculateMetrics(statusGroupDb);

            var alertasEstoque = await _estoqueEngine.ObterAlertasDeEstoqueAsync();

            return new DashboardDto
            {
                Ordens = ordensOrdenadas,
                ChartLabels = metrics.ChartLabels,
                ChartData = metrics.ChartData,
                TotalAbertas = metrics.TotalAbertas,
                EquipamentosProntos = metrics.EquipamentosProntos,
                FaturamentoPrevisto = metrics.FaturamentoPrevisto,
                TotalOrdens = totalOrdens,
                CurrentPage = page,
                TotalPages = totalPages,
                AlertasEstoque = alertasEstoque
            };
        }

        private IQueryable<OrdemServico> ApplyFilters(string? termoBusca, string? filtroStatus)
        {
            var query = _context.OrdensServico.Include(o => o.Cliente).AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(termoBusca))
            {
                bool ehIdNumerico = int.TryParse(termoBusca, out var osId);
                query = query.Where(o =>
                    (o.Cliente != null && o.Cliente.Nome != null && o.Cliente.Nome.Contains(termoBusca))
                    || o.Equipamento.Contains(termoBusca)
                    || (o.NumeroSerie != null && o.NumeroSerie.Contains(termoBusca))
                    || (ehIdNumerico && o.Id == osId));
            }

            if (!string.IsNullOrWhiteSpace(filtroStatus))
            {
                var statusEquivalentes = OrdemServicoStateMachine.ObterAliasesDoEstagio(filtroStatus);
                query = query.Where(o => statusEquivalentes.Contains(o.Status));
            }

            return query;
        }

        private async Task<(List<StatusGroupDto>? StatusGroupDb, int TotalOrdens)> GetStatusGroupDataAsync(IQueryable<OrdemServico> query, bool hasFilters)
        {
            List<StatusGroupDto>? statusGroupDb = null;
            int totalOrdens;

            if (!hasFilters && _cache.IsAvailable)
            {
                var cachedData = await _cache.GetAsync<DashboardCachedData>(CacheKeyDashboardMetrics);

                if (cachedData == null)
                {
                    statusGroupDb = await _context.OrdensServico
                        .AsNoTracking()
                        .GroupBy(o => o.Status)
                        .Select(g => new StatusGroupDto
                        {
                            Status = g.Key,
                            Count = g.Count(),
                            TotalValor = g.Sum(x => x.ValorOrcamento)
                        })
                        .ToListAsync();

                    totalOrdens = await _context.OrdensServico.CountAsync();

                    cachedData = new DashboardCachedData
                    {
                        StatusGroups = statusGroupDb,
                        TotalOrdens = totalOrdens
                    };
                    await _cache.SetAsync(CacheKeyDashboardMetrics, cachedData, CacheDuration);
                }
                else
                {
                    statusGroupDb = cachedData.StatusGroups;
                    totalOrdens = cachedData.TotalOrdens;
                }
            }
            else
            {
                statusGroupDb = await query
                    .GroupBy(o => o.Status)
                    .Select(g => new StatusGroupDto
                    {
                        Status = g.Key,
                        Count = g.Count(),
                        TotalValor = g.Sum(x => x.ValorOrcamento)
                    })
                    .ToListAsync();

                totalOrdens = await query.CountAsync();
            }

            return (statusGroupDb, totalOrdens);
        }

        private async Task<List<OrdemServico>> GetPagedOrdersAsync(IQueryable<OrdemServico> query, int page, int pageSize)
        {
            return await query
                .OrderByDescending(o => o.DataEntrada)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
        }

        private static (List<string> ChartLabels, List<int> ChartData, int TotalAbertas, int EquipamentosProntos, decimal FaturamentoPrevisto) CalculateMetrics(List<StatusGroupDto>? statusGroupDb)
        {
            int totalAbertas = 0;
            int equipamentosProntos = 0;
            decimal faturamentoPrevisto = 0;

            var contagemPorEstagio = new Dictionary<string, int>(StringComparer.Ordinal);

            if (statusGroupDb != null)
            {
                foreach (var g in statusGroupDb)
                {
                    var estagio = OrdemServicoStateMachine.ObterEstagio(g.Status);

                    switch (estagio.Categoria)
                    {
                        case CategoriaWorkflowOrdemServico.Aberta:
                            totalAbertas += g.Count;
                            faturamentoPrevisto += g.TotalValor;
                            break;
                        case CategoriaWorkflowOrdemServico.Pronta:
                            equipamentosProntos += g.Count;
                            faturamentoPrevisto += g.TotalValor;
                            break;
                        case CategoriaWorkflowOrdemServico.Entregue:
                        case CategoriaWorkflowOrdemServico.Cancelada:
                            break;
                    }

                    if (contagemPorEstagio.TryGetValue(estagio.Chave, out var acumulado))
                    {
                        contagemPorEstagio[estagio.Chave] = acumulado + g.Count;
                    }
                    else
                    {
                        contagemPorEstagio[estagio.Chave] = g.Count;
                    }
                }
            }

            return (contagemPorEstagio.Keys.ToList(), contagemPorEstagio.Values.ToList(), totalAbertas, equipamentosProntos, faturamentoPrevisto);
        }
    }
}
