using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class FiatSettings
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public string BaseCurrency { get; set; } = "USD";
        public bool UseInverse { get; set; } = false;

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;

        public List<FiatTargetCurrency> Targets { get; set; } = new();
    }
}