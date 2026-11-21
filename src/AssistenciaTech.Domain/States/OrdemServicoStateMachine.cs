using System;
using System.Collections.Generic;
using System.Linq;
using AssistenciaTech.Domain.Entities;
using AssistenciaTech.Domain.Interfaces;

namespace AssistenciaTech.Domain.States;

public class AguardandoAprovacaoState : IOrdemServicoState
{
    public void Avancar(OrdemServico os) => os.DefinirEstado(new EmReparoState());

    public void Cancelar(OrdemServico os, string motivo)
    {
        os.DefinirCancelamento(motivo);
        os.DefinirEstado(new CanceladoState());
    }

    public string ObterStatusNome() => OrdemServicoStateMachine.AguardandoAprovacao;
}

public class AguardandoPecasState : IOrdemServicoState
{
    public void Avancar(OrdemServico os) => os.DefinirEstado(new EmReparoState());

    public void Cancelar(OrdemServico os, string motivo)
    {
        os.DefinirCancelamento(motivo);
        os.DefinirEstado(new CanceladoState());
    }

    public string ObterStatusNome() => OrdemServicoStateMachine.AguardandoPecas;
}

public class EmReparoState : IOrdemServicoState
{
    public void Avancar(OrdemServico os) => os.DefinirEstado(new ProntoState());

    public void Cancelar(OrdemServico os, string motivo)
    {
        os.DefinirCancelamento(motivo);
        os.DefinirEstado(new CanceladoState());
    }

    public string ObterStatusNome() => OrdemServicoStateMachine.EmReparo;
}

/// <summary>
/// Categorias operacionais consolidadas para agrupamento de KPIs e filtros do painel.
/// </summary>
public enum CategoriaWorkflowOrdemServico
{
    Aberta,
    Pronta,
    Entregue,
    Cancelada
}

/// <summary>
/// Definição canônica de um estágio do ciclo de vida da Ordem de Serviço,
/// reunindo aliases legados, categoria analítica, metadados de UI e transições permitidas.
/// </summary>
public sealed record OrdemServicoEstagio(
    string Chave,
    string RotuloCurto,
    string RotuloCompleto,
    CategoriaWorkflowOrdemServico Categoria,
    string BadgeClass,
    string IconClass,
    bool ExibirNoKanban,
    IReadOnlyList<string> Aliases,
    IReadOnlyList<string> ProximosStatusPermitidos)
{
    public bool EhTerminal => ProximosStatusPermitidos.Count == 0;
}

/// <summary>
/// Máquina de estados unificada e catálogo canônico de workflow da Ordem de Serviço.
/// Concentra normalização de aliases legados, matriz de transições, regras de estoque e metadados operacionais.
/// </summary>
public static class OrdemServicoStateMachine
{
    public const string Recebido = "Recebido";
    public const string EmAnalise = "Em Análise";
    public const string AguardandoAprovacao = "Aguardando Aprovação do Orçamento";
    public const string AguardandoPecas = "Aguardando Peças";
    public const string EmReparo = "Em Reparo";
    public const string Concluido = "Concluído";
    public const string ProntoParaRetirada = "Pronto para Retirada";
    public const string Entregue = "Entregue ao Cliente";
    public const string EntregueCurto = "Entregue";
    public const string Cancelado = "Cancelado";

    private static readonly IReadOnlyList<OrdemServicoEstagio> _catalogo = new List<OrdemServicoEstagio>
    {
        new(
            Recebido,
            "Recebido",
            "Recebido",
            CategoriaWorkflowOrdemServico.Aberta,
            "bg-secondary",
            "bi-inbox",
            ExibirNoKanban: true,
            Aliases: Array.Empty<string>(),
            ProximosStatusPermitidos: new[] { EmAnalise, Cancelado }),
        new(
            EmAnalise,
            "Em Análise",
            "Em Análise",
            CategoriaWorkflowOrdemServico.Aberta,
            "bg-warning",
            "bi-search",
            ExibirNoKanban: true,
            Aliases: Array.Empty<string>(),
            ProximosStatusPermitidos: new[] { AguardandoAprovacao, AguardandoPecas, EmReparo, Cancelado }),
        new(
            AguardandoAprovacao,
            "Aguardando Aprovação",
            "Aguardando Aprovação do Orçamento",
            CategoriaWorkflowOrdemServico.Aberta,
            "bg-info",
            "bi-hourglass-split",
            ExibirNoKanban: true,
            Aliases: new[] { "Aguardando Aprovação" },
            ProximosStatusPermitidos: new[] { AguardandoPecas, EmReparo, Cancelado }),
        new(
            AguardandoPecas,
            "Aguardando Peças",
            "Aguardando Peças",
            CategoriaWorkflowOrdemServico.Aberta,
            "bg-danger",
            "bi-box-seam",
            ExibirNoKanban: true,
            Aliases: Array.Empty<string>(),
            ProximosStatusPermitidos: new[] { EmReparo, Cancelado }),
        new(
            EmReparo,
            "Em Reparo",
            "Em Reparo",
            CategoriaWorkflowOrdemServico.Aberta,
            "bg-primary",
            "bi-tools",
            ExibirNoKanban: true,
            Aliases: Array.Empty<string>(),
            ProximosStatusPermitidos: new[] { AguardandoPecas, Concluido, Cancelado }),
        new(
            Concluido,
            "Concluído",
            "Concluído",
            CategoriaWorkflowOrdemServico.Pronta,
            "bg-success",
            "bi-check2-circle",
            ExibirNoKanban: true,
            Aliases: new[] { ProntoParaRetirada },
            ProximosStatusPermitidos: new[] { Entregue, EmReparo, Cancelado }),
        new(
            Entregue,
            "Entregue",
            "Entregue ao Cliente",
            CategoriaWorkflowOrdemServico.Entregue,
            "bg-dark",
            "bi-bag-check",
            ExibirNoKanban: true,
            Aliases: new[] { EntregueCurto },
            ProximosStatusPermitidos: Array.Empty<string>()),
        new(
            Cancelado,
            "Cancelado",
            "Cancelado",
            CategoriaWorkflowOrdemServico.Cancelada,
            "bg-secondary",
            "bi-x-circle",
            ExibirNoKanban: false,
            Aliases: Array.Empty<string>(),
            ProximosStatusPermitidos: Array.Empty<string>())
    }.AsReadOnly();

    private static readonly IReadOnlyList<OrdemServicoEstagio> _colunasKanban =
        _catalogo.Where(e => e.ExibirNoKanban).ToList().AsReadOnly();

    private static readonly Dictionary<string, OrdemServicoEstagio> _indicePorNome = BuildIndicePorNome();

    private static Dictionary<string, OrdemServicoEstagio> BuildIndicePorNome()
    {
        var mapa = new Dictionary<string, OrdemServicoEstagio>(StringComparer.OrdinalIgnoreCase);
        foreach (var estagio in _catalogo)
        {
            mapa[estagio.Chave] = estagio;
            foreach (var alias in estagio.Aliases)
            {
                mapa[alias] = estagio;
            }
        }
        return mapa;
    }

    public static IReadOnlyList<OrdemServicoEstagio> Catalogo => _catalogo;

    public static IReadOnlyList<OrdemServicoEstagio> ColunasKanban => _colunasKanban;

    public static bool TentarObterEstagio(string? status, out OrdemServicoEstagio estagio)
    {
        if (!string.IsNullOrWhiteSpace(status) && _indicePorNome.TryGetValue(status.Trim(), out var encontrado))
        {
            estagio = encontrado;
            return true;
        }

        estagio = _catalogo[0];
        return false;
    }

    public static OrdemServicoEstagio ObterEstagio(string? status) =>
        TentarObterEstagio(status, out var estagio) ? estagio : _catalogo[0];

    public static string NormalizarStatus(string? status) => ObterEstagio(status).Chave;

    public static IReadOnlyList<string> ObterAliasesDoEstagio(string? status)
    {
        if (TentarObterEstagio(status, out var estagio))
        {
            if (estagio.Aliases.Count == 0)
            {
                return new[] { estagio.Chave };
            }

            var lista = new List<string>(1 + estagio.Aliases.Count) { estagio.Chave };
            lista.AddRange(estagio.Aliases);
            return lista;
        }

        return string.IsNullOrWhiteSpace(status) ? Array.Empty<string>() : new[] { status.Trim() };
    }

    public static IReadOnlyList<OrdemServicoEstagio> ObterOpcoesTransicao(string? statusAtual)
    {
        var estagioAtual = ObterEstagio(statusAtual);
        if (estagioAtual.ProximosStatusPermitidos.Count == 0)
        {
            return new[] { estagioAtual };
        }

        var opcoes = new List<OrdemServicoEstagio>(1 + estagioAtual.ProximosStatusPermitidos.Count) { estagioAtual };
        foreach (var destino in estagioAtual.ProximosStatusPermitidos)
        {
            opcoes.Add(ObterEstagio(destino));
        }

        return opcoes;
    }

    public static bool EhMesmoEstagio(string? statusA, string? statusB)
    {
        if (TentarObterEstagio(statusA, out var estagioA) && TentarObterEstagio(statusB, out var estagioB))
        {
            return estagioA.Chave == estagioB.Chave;
        }

        return string.Equals(statusA?.Trim(), statusB?.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static IOrdemServicoState ResolverEstado(string? status)
    {
        return ObterEstagio(status).Chave switch
        {
            Recebido => new RecebidoState(),
            EmAnalise => new EmAnaliseState(),
            AguardandoAprovacao => new AguardandoAprovacaoState(),
            AguardandoPecas => new AguardandoPecasState(),
            EmReparo => new EmReparoState(),
            Concluido => new ProntoState(),
            Entregue => new EntregueState(),
            Cancelado => new CanceladoState(),
            _ => new RecebidoState()
        };
    }

    public static bool ValidarTransicao(
        string? statusAtual,
        string? novoStatus,
        bool possuiBackupNaoDevolvido,
        string? nomeEquipamentoBackup,
        out string? mensagemErro)
    {
        mensagemErro = null;

        if (!TentarObterEstagio(novoStatus, out var estagioDestino))
        {
            mensagemErro = $"Status de destino '{novoStatus}' não pertence ao catálogo do workflow.";
            return false;
        }

        OrdemServicoEstagio estagioAtual;
        if (string.IsNullOrWhiteSpace(statusAtual))
        {
            estagioAtual = _catalogo[0];
        }
        else if (!TentarObterEstagio(statusAtual, out estagioAtual))
        {
            mensagemErro = $"Status atual '{statusAtual}' não pertence ao catálogo do workflow.";
            return false;
        }

        if (estagioAtual.Chave != estagioDestino.Chave)
        {
            if (estagioAtual.EhTerminal)
            {
                mensagemErro = $"Ordens no estágio terminal '{estagioAtual.Chave}' não podem ser reabertas ou movidas.";
                return false;
            }

            if (!estagioAtual.ProximosStatusPermitidos.Contains(estagioDestino.Chave))
            {
                mensagemErro = $"Transição inválida de '{estagioAtual.Chave}' para '{estagioDestino.Chave}'.";
                return false;
            }
        }

        if (estagioDestino.Chave == Entregue && possuiBackupNaoDevolvido)
        {
            var descricao = string.IsNullOrWhiteSpace(nomeEquipamentoBackup) ? "Backup" : nomeEquipamentoBackup;
            mensagemErro = $"O status não pode ser 'Entregue' até que o equipamento '{descricao}' seja devolvido no sistema.";
            return false;
        }

        return true;
    }

    private static string? ObterChaveOuOriginal(string? status) =>
        TentarObterEstagio(status, out var estagio) ? estagio.Chave : status;

    public static bool ExigeBaixaDeEstoque(string? statusAnterior, string? novoStatus, DateTime? dataConclusaoExistente)
    {
        var destinoNormalizado = ObterChaveOuOriginal(novoStatus);
        bool ehStatusFinal = destinoNormalizado == Concluido || destinoNormalizado == Entregue;
        return ehStatusFinal && dataConclusaoExistente == null;
    }

    public static bool ExigeEstornoDeEstoque(string? statusAnterior, string? novoStatus)
    {
        var anteriorNormalizado = ObterChaveOuOriginal(statusAnterior);
        var destinoNormalizado = ObterChaveOuOriginal(novoStatus);

        bool eraConcluido = anteriorNormalizado == Concluido;
        bool deixouDeSerFinal = destinoNormalizado != Concluido && destinoNormalizado != Entregue;
        return eraConcluido && deixouDeSerFinal;
    }
}
