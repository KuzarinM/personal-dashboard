using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class CryptoWatchlistItem
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        // CoinGecko ID, например: "bitcoin", "the-open-network"
        public string CoinId { get; set; } = "";
        public int SortOrder { get; set; }

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;
    }
}