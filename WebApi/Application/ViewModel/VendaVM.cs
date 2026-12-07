using System.ComponentModel.DataAnnotations.Schema;

namespace WebApi.Application.ViewModel
{

    public class VendaVM
    {
        public long? Id { get; set; }        

        public required string Descricao { get; set; }

        public required string VendedorNome { get; set; }
        public string? GrupoVendedor { get; set; }

        public long VendedorId { get; set; }
             
        public Decimal Valor { get; set; }

        public DateTime DtInclusao { get; set; }

        public DateTime? DtAlteracao { get; set; }

        public DateTime? DtExclusao { get; set; }

    }
}
