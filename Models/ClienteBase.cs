using System.ComponentModel.DataAnnotations;

namespace AssistenciaTech.Models
{
    public abstract class ClienteBase
    {
        [Required(ErrorMessage = "O nome é obrigatório.")]
        [StringLength(100)]
        public string Nome { get; set; } = string.Empty;

        [Required(ErrorMessage = "O CPF é obrigatório para consulta.")]
        [StringLength(14, MinimumLength = 11, ErrorMessage = "CPF inválido.")]
        public string Cpf { get; set; } = string.Empty;

        [Required(ErrorMessage = "O telefone é obrigatório.")]
        [Phone]
        public string Telefone { get; set; } = string.Empty;

        [EmailAddress(ErrorMessage = "E-mail inválido.")]
        public string? Email { get; set; }

        [Display(Name = "Telegram Chat ID")]
        public string? TelegramChatId { get; set; }

        /// <summary>
        /// Hash da senha de acesso à área do cliente (PasswordHasher&lt;Cliente&gt;).
        /// Nunca armazena a senha em texto claro. Nulo = cliente sem senha definida
        /// (não consegue entrar até que o administrador defina uma).
        /// </summary>
        public string? SenhaHash { get; set; }
    }
}
