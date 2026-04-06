namespace DocumentAiGenerator.Services
{
    public class DocxGenerationOptions
    {
        public bool IncludeToc { get; set; } = true;
        public bool IncludeHeaderFooter { get; set; } = true;
        public string? TemplatePath { get; set; }
        public string Format { get; set; } = "docx"; // docx or pdf
        public int? TemplateProfileId { get; set; }
    }

    public interface IDocxGeneratorService
    {
        Task<byte[]> GenerateDocxAsync(string sessionId, DocxGenerationOptions options);
        Task<byte[]> GeneratePdfAsync(string sessionId, DocxGenerationOptions options);
    }
}
