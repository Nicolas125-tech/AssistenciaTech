using System;
using System.ComponentModel.DataAnnotations;

namespace AssistenciaTech.Models
{
    /// <summary>
    /// Vínculo de uso único entre um cliente e um chat do Telegram, criado a partir
    /// do link de ativação enviado pela assistência. O token opaco nunca é
    /// persistido em claro: guarda-se apenas o hash SHA256 dele.
    /// </summary>
    public class VinculoTelegram
    {
        [Key]
        public int Id { get; set; }

        /// <summary>Hash SHA256 (hex, minúsculo) do token opaco do link ?start=.</summary>
        [Required]
        public string TokenHash { get; set; } = string.Empty;

        public int ClienteId { get; set; }

        public Cliente? Cliente { get; set; }

        public DateTime DataCriacao { get; set; }

        public DateTime DataExpiracao { get; set; }

        /// <summary>Quando o token foi usado para vincular (null enquanto pendente).</summary>
        public DateTime? UtilizadoEm { get; set; }

        /// <summary>Chat que usou o token (null enquanto pendente).</summary>
        public string? ChatIdVinculado { get; set; }
    }
}
