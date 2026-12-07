using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WebApi.Domain.Model
{
    [Table("Fotos")]
    public class Foto
    {
        [Key]
        public long? Id { get; set; }

        public long VendedorId { get; set; }

        public string? NomeArquivo { get; set; }

        public string TipoArquivo { get; set; } = null!;

        public byte[] ConteudoArquivo { get; set; } = null!;

        public DateTime DtInclusao { get; set; } = DateTime.UtcNow;

        public DateTime? DtExclusao { get; set; }       

    }
}
