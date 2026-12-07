using System.ComponentModel.DataAnnotations;

namespace WebApp.Models
{
    public class Foto
    {
        [Key]
        public long Id { get; set; }

        public long? VendedorId { get; set; }

        public string NomeArquivo { get; set; } = string.Empty;

        public string TipoArquivo { get; set; } = string.Empty;

        public byte[] ConteudoArquivo { get; set; } = Array.Empty<byte>();

        public DateTime DtInclusao { get; set; }

        public DateTime? DtExclusao { get; set; }

        public virtual Vendedor Vendedores { get; set; } = null!;
    }
}