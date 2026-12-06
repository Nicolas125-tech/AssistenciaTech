using System;
using AssistenciaTech.Services;
using FluentAssertions;
using Xunit;

namespace AssistenciaTech.Application.Tests.Services
{
    public class PixBrCodeTests
    {
        [Fact]
        public void CalcularCrc16_VetorConhecido_Retorna29B1()
        {
            // Vetor de referência do CRC16-CCITT (polinômio 0x1021, início 0xFFFF).
            PixBrCode.CalcularCrc16("123456789").Should().Be("29B1");
        }

        [Fact]
        public void CalcularCrc16_StringVazia_RetornaFFFF()
        {
            PixBrCode.CalcularCrc16(string.Empty).Should().Be("FFFF");
        }

        [Fact]
        public void GerarPayload_ValoresFixos_GeraPayloadEsperado()
        {
            // Payload esperado calculado por implementação independente (vetor de referência).
            const string esperado = "00020101021226330014br.gov.bcb.pix0111123456789015204000053039865406450.005802BR5915AssistenciaTech6009Sao Paulo62290525TXIDTESTE12345678901234566304F22D";

            string payload = PixBrCode.GerarPayload("12345678901", "TXIDTESTE1234567890123456", 450.00m);

            payload.Should().Be(esperado);
        }

        [Fact]
        public void GerarPayload_CrcNoFinal_ConfereComRecalculo()
        {
            string payload = PixBrCode.GerarPayload("12345678901", "TXIDTESTE1234567890123456", 450.00m);

            payload.Should().MatchRegex("6304[0-9A-F]{4}$");
            PixBrCode.CalcularCrc16(payload[..^4]).Should().Be(payload[^4..]);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void GerarPayload_ChavePixVazia_LancaArgumentException(string chavePix)
        {
            Action act = () => PixBrCode.GerarPayload(chavePix, "TXIDTESTE1234567890123456", 100m);

            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void GerarPayload_ValorZeroOuNegativo_LancaArgumentException()
        {
            Action act = () => PixBrCode.GerarPayload("12345678901", "TXIDTESTE1234567890123456", 0m);

            act.Should().Throw<ArgumentException>();
        }
    }
}
