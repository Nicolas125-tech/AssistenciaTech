using System.ComponentModel.DataAnnotations;

namespace AssistenciaTech.Models
{
    public class Usuario
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(100)]
        public string Username { get; set; } = string.Empty;

        [Required]
        public string PasswordHash { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Role { get; set; } = "Administrador";

        public int? TecnicoId { get; set; }

        public Tecnico? Tecnico { get; set; }
    }
}
