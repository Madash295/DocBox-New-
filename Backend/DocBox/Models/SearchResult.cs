namespace DocBox.Models
{
    public class SearchResult
    {
        public string FileName { get; set; }
        public string RelativePath { get; set; }

        public int? ContentScore { get; set; }
        public int? ContentMatchCount { get; set; }
        public string ContentPreview { get; set; }

       
        public List<string> MatchLocations { get; set; } = new();
    }
}
