using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class WeatherSettings
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public string CityName { get; set; } = "";

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;
    }
}