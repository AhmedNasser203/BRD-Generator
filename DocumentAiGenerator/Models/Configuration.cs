namespace DocumentAiGenerator.Models
{
    public class DocxSettings
    {
        public string TemplatePath { get; set; } = "Templates/brs-template.docx";
        public bool DefaultIncludeToc { get; set; } = true;
        public bool DefaultIncludeHeaderFooter { get; set; } = true;
        public int MaxGenerationTimeSeconds { get; set; } = 60;
    }

    public class QualitySettings
    {
        public int MinScoreForGeneration { get; set; } = 0;
        public int WarnScoreThreshold { get; set; } = 85;
        public bool AutoReviewOnGenerate { get; set; } = true;
    }
}
