using System;
using System.Collections.Generic;
using System.IO;

namespace OrbisAI.UI
{
    internal sealed class ModelDefinition
    {
        public string Id { get; private set; }
        public string DisplayName { get; private set; }
        public string BaseModel { get; private set; }
        public string Architecture { get; private set; }
        public string Quantization { get; private set; }
        public uint GgufFileType { get; private set; }
        public string SourceRepository { get; private set; }
        public string SourceRevision { get; private set; }
        public string ExpectedSha256 { get; private set; }
        public string FileName { get; private set; }
        public string RelativeInstallPath { get; private set; }
        public long FileSizeBytes { get; private set; }

        private ModelDefinition(string id, string displayName, string baseModel,
            string architecture, string quantization, uint ggufFileType,
            string sourceRepository, string sourceRevision, string expectedSha256,
            string fileName, string relativeInstallPath, long fileSizeBytes)
        {
            Id = id;
            DisplayName = displayName;
            BaseModel = baseModel;
            Architecture = architecture;
            Quantization = quantization;
            GgufFileType = ggufFileType;
            SourceRepository = sourceRepository;
            SourceRevision = sourceRevision;
            ExpectedSha256 = expectedSha256;
            FileName = fileName;
            RelativeInstallPath = relativeInstallPath;
            FileSizeBytes = fileSizeBytes;
        }

        private static readonly IList<ModelDefinition> Definitions = new List<ModelDefinition>
        {
            new ModelDefinition("orbis-nano", "Orbis Nano",
                "HuggingFaceTB/SmolLM2-360M-Instruct", "llama", "Q4_K_M", 15U,
                "unsloth/SmolLM2-360M-Instruct-GGUF",
                "391ed11137586e383b1be0fab9acf01d282c2e11",
                "16c7f1667fea34bacad196a57b548effcb37614db4ab5677a20c8c7b823b9e63",
                "SmolLM2-360M-Instruct-Q4_K_M.gguf",
                Path.Combine("models", "nano", "SmolLM2-360M-Instruct-Q4_K_M.gguf"), 270590560L),
            new ModelDefinition("orbis-lite", "Orbis Lite",
                "Qwen/Qwen3-0.6B", "qwen3", "Q4_K_M", 15U,
                "SandLogicTechnologies/Qwen3-GGUF",
                "0ff80557816c928e1150755a76ca4f8a7c389311",
                "9acfc1e001311f34b4252001b626f2e466d592a42065f66571bff3790d4e1b14",
                "Qwen_Qwen3-0.6B-Q4_K_M.gguf",
                Path.Combine("models", "lite", "Qwen_Qwen3-0.6B-Q4_K_M.gguf"), 484220320L),
            new ModelDefinition("orbis-plus", "Orbis Plus",
                "Qwen/Qwen2.5-1.5B-Instruct", "qwen2", "Q4_K_M", 15U,
                "second-state/Qwen2.5-1.5B-Instruct-GGUF",
                "8627dadc44ba2398576a98a26de73802f92ba77a",
                "8ffcf166d3467df1c38991fa6196c8798b7e2bb9101d8fa34f6cd3c186913f14",
                "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf",
                Path.Combine("models", "plus", "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf"), 986048512L)
        };

        public static IList<ModelDefinition> All
        {
            get { return new List<ModelDefinition>(Definitions).AsReadOnly(); }
        }

        public static ModelDefinition Find(string id)
        {
            foreach (ModelDefinition model in Definitions)
                if (string.Equals(model.Id, id, StringComparison.Ordinal))
                    return model;
            return null;
        }
    }
    internal static class ModelCatalog
    {
        public static IList<ModelDefinition> All
        {
            get { return ModelDefinition.All; }
        }

        public static ModelDefinition Find(string id)
        {
            return ModelDefinition.Find(id);
        }
    }
}
