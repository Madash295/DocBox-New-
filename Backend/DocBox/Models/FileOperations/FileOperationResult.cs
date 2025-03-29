namespace DocBox.Models.FileOperations
{
    public class FileOperationResult
    {
      
            public string SourcePath { get; set; }
            public string NewPath { get; set; }
            public bool Success { get; set; }
            public string Message { get; set; }
            public string Error { get; set; }
        
    }
}

public enum FileOperation { Copy, Move }