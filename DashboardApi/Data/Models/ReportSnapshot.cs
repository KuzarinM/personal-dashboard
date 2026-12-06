namespace DashboardApi.Data.Models
{
    public class ReportSnapshot
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int? DashboardId { get; set; }
        public DateTime CreatedAt { get; set; }
        public string NotesJson { get; set; } = "[]";
        public string LinksJson { get; set; } = "[]";
    }
}