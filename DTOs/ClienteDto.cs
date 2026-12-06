using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using AssistenciaTech.Models;

namespace AssistenciaTech.DTOs
{
    public class ClienteCreateDto : ClienteBase
    {
        /// <summary>
        /// Senha em texto claro informada pelo administrador. Nunca é persistida:
        /// o controller gera o hash e grava em <see cref="ClienteBase.SenhaHash"/>.
        /// Opcional no cadastro — sem senha, o cliente não consegue entrar na área do cliente.
        /// </summary>
        [NotMapped]
        [Display(Name = "Senha de acesso")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "A senha deve ter ao menos 6 caracteres.")]
        [DataType(DataType.Password)]
        public string? Senha { get; set; }
    }

    public class ClienteUpdateDto : ClienteBase
    {
        [Required]
        public int Id { get; set; }

        /// <summary>
        /// Nova senha em texto claro. Preencher apenas para definir ou trocar a senha;
        /// em branco, a senha atual é mantida. Nunca é persistida em texto claro.
        /// </summary>
        [NotMapped]
        [Display(Name = "Senha de acesso")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "A senha deve ter ao menos 6 caracteres.")]
        [DataType(DataType.Password)]
        public string? Senha { get; set; }
    }
}
