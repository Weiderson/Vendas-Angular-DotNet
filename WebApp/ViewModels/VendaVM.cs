using System.ComponentModel;

namespace WebApp.ViewModels
{
    public class VendaVM
    {
        public long? Id { get; set; }

        [DisplayName("Vendedor")]
        public string VendedorNome { get; set; } = string.Empty;
        public string? GrupoVendedor { get; set; }
        public long VendedorId { get; set; }

        [DisplayName("Descrição")]
        public string Descricao { get; set; } = string.Empty;

        public Decimal Valor { get; set; }

        [DisplayName("Valor")]
        public string ValorCurrency { get; set; } = string.Empty;

        [DisplayName("Data")]
        public DateTime DtInclusao { get; set; } = DateTime.UtcNow;

        public DateTime? DtAlteracao { get; set; }

        public DateTime? DtExclusao { get; set; }

        [DisplayName("Data da venda")]
        public string DtInclusaoStr { get; set; } = string.Empty;
    }
}
