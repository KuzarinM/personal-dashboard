using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class FiatTargetCurrency
    {
        public int Id { get; set; }
        public int FiatSettingsId { get; set; }
        public string CurrencyCode { get; set; } = "";
        public int SortOrder { get; set; }

        [JsonIgnore]
        public FiatSettings FiatSettings { get; set; } = null!;
    }
}