using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace WebApi.Domain.Model
{
    [Table("Vendedores")]
    public class Vendedor
    {  
        [Key]
        public long? Id { get; set; }

        public string NomeCompleto { get; set; } = null!;

        public string DocumentoTipo { get; set; } = null!;

        public string DocumentoNumero { get; set; } = null!;

        public string Telefone { get; set; } = null!;

        public string Relacionamento { get; set; } = null!;

        public string Situacao { get; set; } = null!;

        public string Email { get; set; } = null!;

        [JsonIgnore]
        public DateTime DtInclusao { get; set; } = DateTime.UtcNow;

        [JsonIgnore]
        public DateTime? DtAlteracao { get; set; }

        [JsonIgnore]
        public DateTime? DtExclusao { get; set; }


    }
}
