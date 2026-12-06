using System;
using System.Globalization;
using System.Text;

namespace AssistenciaTech.Services
{
    /// <summary>
    /// Geração de BR Code Pix (EMV) com CRC16-CCITT (polinômio 0x1021, valor inicial 0xFFFF),
    /// conforme o padrão do Banco Central para iniciação do Pix.
    ///
    /// Monta apenas o payload "copia e cola" a partir de uma chave Pix já configurada.
    /// Não há integração com PSP e nenhum valor é inventado: sem chave Pix configurada
    /// o chamador não deve gerar QR Code.
    /// </summary>
    public static class PixBrCode
    {
        public const string GuiPix = "br.gov.bcb.pix";
        public const string NomeRecebedorPadrao = "AssistenciaTech";
        public const string CidadeRecebedorPadrao = "Sao Paulo";

        /// <summary>
        /// Calcula o CRC16-CCITT (0xFFFF) do payload e retorna 4 dígitos hexadecimais
        /// em maiúsculas. Vetor de referência: CRC16("123456789") = "29B1".
        /// </summary>
        public static string CalcularCrc16(string payload)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));

            byte[] bytes = Encoding.UTF8.GetBytes(payload);
            ushort crc = 0xFFFF;

            foreach (byte b in bytes)
            {
                crc ^= (ushort)(b << 8);
                for (int i = 0; i < 8; i++)
                {
                    crc = (crc & 0x8000) != 0
                        ? (ushort)((crc << 1) ^ 0x1021)
                        : (ushort)(crc << 1);
                }
            }

            return crc.ToString("X4");
        }

        /// <summary>
        /// Monta o payload BR Code Pix dinâmico (método de iniciação "12") com a chave Pix,
        /// o TxId e o valor informados, finalizando com o CRC16 calculado ("6304" + CRC).
        /// </summary>
        public static string GerarPayload(string chavePix, string txId, decimal valor, string nomeRecebedor = NomeRecebedorPadrao, string cidadeRecebedor = CidadeRecebedorPadrao)
        {
            if (string.IsNullOrWhiteSpace(chavePix)) throw new ArgumentException("A chave Pix não pode ser vazia.", nameof(chavePix));
            if (string.IsNullOrWhiteSpace(txId)) throw new ArgumentException("O TxId não pode ser vazio.", nameof(txId));
            if (valor <= 0) throw new ArgumentException("O valor deve ser maior que zero.", nameof(valor));

            string gui = Campo("00", GuiPix) + Campo("01", chavePix.Trim());
            var payload = new StringBuilder();
            payload.Append(Campo("00", "01")); // Payload Format Indicator
            payload.Append(Campo("01", "12")); // Point of Initiation Method: dinâmico
            payload.Append(Campo("26", gui)); // Merchant Account Information (Pix)
            payload.Append(Campo("52", "0000")); // Merchant Category Code
            payload.Append(Campo("53", "986")); // Moeda: BRL
            payload.Append(Campo("54", valor.ToString("0.00", CultureInfo.InvariantCulture))); // Valor
            payload.Append(Campo("58", "BR")); // País
            payload.Append(Campo("59", Truncar(nomeRecebedor, 25))); // Nome do recebedor
            payload.Append(Campo("60", Truncar(cidadeRecebedor, 15))); // Cidade do recebedor
            payload.Append(Campo("62", Campo("05", txId))); // Additional Data Field: TxId

            payload.Append("6304");
            payload.Append(CalcularCrc16(payload.ToString()));

            return payload.ToString();
        }

        // Formato EMV: id (2 dígitos) + tamanho em bytes (2 dígitos) + valor.
        private static string Campo(string id, string valor)
        {
            int tamanho = Encoding.UTF8.GetByteCount(valor);
            return $"{id}{tamanho:D2}{valor}";
        }

        private static string Truncar(string valor, int maximoCaracteres)
        {
            if (string.IsNullOrEmpty(valor)) return string.Empty;
            return valor.Length <= maximoCaracteres ? valor : valor.Substring(0, maximoCaracteres);
        }
    }
}
