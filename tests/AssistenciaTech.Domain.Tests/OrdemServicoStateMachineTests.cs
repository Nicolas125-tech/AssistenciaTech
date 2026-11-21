using System;
using System.Linq;
using AssistenciaTech.Domain.States;
using FluentAssertions;
using Xunit;

namespace AssistenciaTech.Domain.Tests;

public class OrdemServicoStateMachineTests
{
    [Theory]
    [InlineData("Recebido", typeof(RecebidoState))]
    [InlineData("Em Análise", typeof(EmAnaliseState))]
    [InlineData("Aguardando Aprovação do Orçamento", typeof(AguardandoAprovacaoState))]
    [InlineData("Aguardando Aprovação", typeof(AguardandoAprovacaoState))]
    [InlineData("Aguardando Peças", typeof(AguardandoPecasState))]
    [InlineData("Em Reparo", typeof(EmReparoState))]
    [InlineData("Concluído", typeof(ProntoState))]
    [InlineData("Pronto para Retirada", typeof(ProntoState))]
    [InlineData("Entregue ao Cliente", typeof(EntregueState))]
    [InlineData("Entregue", typeof(EntregueState))]
    [InlineData("Cancelado", typeof(CanceladoState))]
    public void ResolverEstado_DeveRetornarImplementacaoCorretaDoPadraoState(string status, Type tipoEsperado)
    {
        var estado = OrdemServicoStateMachine.ResolverEstado(status);

        estado.Should().BeOfType(tipoEsperado);
    }

    [Fact]
    public void CatalogoEColunasKanban_DevemExporOitoEstagiosESeteColunasAtivas()
    {
        OrdemServicoStateMachine.Catalogo.Should().HaveCount(8);
        OrdemServicoStateMachine.ColunasKanban.Should().HaveCount(7);
        OrdemServicoStateMachine.ColunasKanban.Select(c => c.Chave)
            .Should().NotContain(OrdemServicoStateMachine.Cancelado);

        var cancelado = OrdemServicoStateMachine.ObterEstagio(OrdemServicoStateMachine.Cancelado);
        cancelado.Categoria.Should().Be(CategoriaWorkflowOrdemServico.Cancelada);
        cancelado.EhTerminal.Should().BeTrue();
        cancelado.ExibirNoKanban.Should().BeFalse();
    }

    [Theory]
    [InlineData("Aguardando Aprovação", OrdemServicoStateMachine.AguardandoAprovacao)]
    [InlineData("Pronto para Retirada", OrdemServicoStateMachine.Concluido)]
    [InlineData("Entregue", OrdemServicoStateMachine.Entregue)]
    [InlineData("  em reparo  ", OrdemServicoStateMachine.EmReparo)]
    public void NormalizarStatus_DeveResolverAliasesLegadosECaseInsensitive(string bruto, string esperado)
    {
        OrdemServicoStateMachine.NormalizarStatus(bruto).Should().Be(esperado);
        OrdemServicoStateMachine.EhMesmoEstagio(bruto, esperado).Should().BeTrue();
    }

    [Fact]
    public void ObterAliasesDoEstagio_DeveIncluirChaveCanonicaEAliasesLegados()
    {
        OrdemServicoStateMachine.ObterAliasesDoEstagio(OrdemServicoStateMachine.Concluido)
            .Should().BeEquivalentTo(new[] { OrdemServicoStateMachine.Concluido, OrdemServicoStateMachine.ProntoParaRetirada });

        OrdemServicoStateMachine.ObterAliasesDoEstagio("Entregue")
            .Should().BeEquivalentTo(new[] { OrdemServicoStateMachine.Entregue, OrdemServicoStateMachine.EntregueCurto });
    }

    [Fact]
    public void ObterOpcoesTransicao_DeveRetornarEstagioAtualEProximosPermitidos()
    {
        var opcoesRecebido = OrdemServicoStateMachine.ObterOpcoesTransicao(OrdemServicoStateMachine.Recebido)
            .Select(e => e.Chave).ToList();
        opcoesRecebido.Should().BeEquivalentTo(new[]
        {
            OrdemServicoStateMachine.Recebido,
            OrdemServicoStateMachine.EmAnalise,
            OrdemServicoStateMachine.Cancelado
        });

        var opcoesEntregue = OrdemServicoStateMachine.ObterOpcoesTransicao(OrdemServicoStateMachine.Entregue)
            .Select(e => e.Chave).ToList();
        opcoesEntregue.Should().Equal(OrdemServicoStateMachine.Entregue);
    }

    [Fact]
    public void ValidarTransicao_ParaEntregueComBackupPendente_DeveRetornarFalsoComMensagemDeDominio()
    {
        var valido = OrdemServicoStateMachine.ValidarTransicao(
            statusAtual: "Concluído",
            novoStatus: "Entregue ao Cliente",
            possuiBackupNaoDevolvido: true,
            nomeEquipamentoBackup: "Notebook Reserva #01",
            out var erro);

        valido.Should().BeFalse();
        erro.Should().Contain("Notebook Reserva #01");
    }

    [Fact]
    public void ValidarTransicao_ParaEntregueSemBackupPendente_DeveRetornarVerdadeiro()
    {
        var valido = OrdemServicoStateMachine.ValidarTransicao(
            statusAtual: "Concluído",
            novoStatus: "Entregue ao Cliente",
            possuiBackupNaoDevolvido: false,
            nomeEquipamentoBackup: null,
            out var erro);

        valido.Should().BeTrue();
        erro.Should().BeNull();
    }

    [Theory]
    [InlineData("Recebido", "Recebido")]
    [InlineData("Recebido", "Em Análise")]
    [InlineData("Em Análise", "Em Reparo")]
    [InlineData("Em Reparo", "Concluído")]
    [InlineData("Concluído", "Em Reparo")]
    [InlineData("Pronto para Retirada", "Entregue")]
    [InlineData("Em Reparo", "Cancelado")]
    public void ValidarTransicao_QuandoPermitidaNaMatriz_DeveRetornarVerdadeiro(string atual, string destino)
    {
        var valido = OrdemServicoStateMachine.ValidarTransicao(
            atual,
            destino,
            possuiBackupNaoDevolvido: false,
            nomeEquipamentoBackup: null,
            out var erro);

        valido.Should().BeTrue();
        erro.Should().BeNull();
    }

    [Theory]
    [InlineData("Recebido", "Entregue ao Cliente")]
    [InlineData("Recebido", "Concluído")]
    [InlineData("Em Análise", "Entregue ao Cliente")]
    [InlineData("Entregue ao Cliente", "Em Reparo")]
    [InlineData("Cancelado", "Recebido")]
    [InlineData("Em Reparo", "Status Desconhecido")]
    public void ValidarTransicao_QuandoInvalidaOuTerminal_DeveRetornarFalso(string atual, string destino)
    {
        var valido = OrdemServicoStateMachine.ValidarTransicao(
            atual,
            destino,
            possuiBackupNaoDevolvido: false,
            nomeEquipamentoBackup: null,
            out var erro);

        valido.Should().BeFalse();
        erro.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void ExigeBaixaDeEstoque_QuandoTransicionaParaConcluidoOuEntregue_DeveRetornarVerdadeiro()
    {
        OrdemServicoStateMachine.ExigeBaixaDeEstoque("Em Reparo", "Concluído", dataConclusaoExistente: null)
            .Should().BeTrue();

        OrdemServicoStateMachine.ExigeBaixaDeEstoque("Em Reparo", "Pronto para Retirada", dataConclusaoExistente: null)
            .Should().BeTrue();

        OrdemServicoStateMachine.ExigeEstornoDeEstoque("Concluído", "Em Reparo")
            .Should().BeTrue();

        OrdemServicoStateMachine.ExigeEstornoDeEstoque("Pronto para Retirada", "Cancelado")
            .Should().BeTrue();
    }
}
