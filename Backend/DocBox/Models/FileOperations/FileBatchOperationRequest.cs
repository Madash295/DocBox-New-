namespace DocBox.Models.FileOperations
{
    public class FileBatchOperationRequest
    {
        public List<string> SourcePaths { get; set; }
        public string DestinationPath { get; set; }
        public bool OverwriteExisting { get; set; } = false;
    }
}
