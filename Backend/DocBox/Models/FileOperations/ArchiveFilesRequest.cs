namespace DocBox.Models.FileOperations
{
    public class ArchiveFilesRequest
    {
        public List<string> FilePaths { get; set; }
        public string ArchiveName { get; set; }
    }
}
