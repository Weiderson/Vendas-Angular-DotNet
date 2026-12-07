using System.ComponentModel;
using System.Text.Json.Serialization;

namespace WebApp.ViewModels
{
    public class VendedorVM
    {
        public long? Id { get; set; }

        [DisplayName("Vendedor")]
        public string NomeCompleto { get; set; } = string.Empty;

        [DisplayName("E-mail")]
        public string Email { get; set; } = string.Empty;

        public string DocumentoTipo { get; set; } = string.Empty;

        public string DocumentoNumero { get; set; } = string.Empty;

        public string Telefone { get; set; } = string.Empty;

        public string Relacionamento { get; set; } = string.Empty;

        public DateTime? DtInclusao { get; set; }

        public DateTime? DtExclusao { get; set; }

        [DisplayName("Situação")]
        public string Situacao { get; set; } = string.Empty;

        public bool FotoCadastrada { get; set; }

        [DisplayName("Percentual/Valor de Vendas Anual")]
        public Decimal ValorTotal { get; set; }

        public string ValorTotalCurrency { get; set; } = string.Empty;

        public string Perc { get; set; } = string.Empty;

        public decimal MetaIndividual { get; set; }

        public string MetaIndividualCurrency { get; set; } = string.Empty;

        [JsonPropertyName("dtExclusaoV")]
        public DateTime? DataPrimeiraVenda { get; set; }

    }
}