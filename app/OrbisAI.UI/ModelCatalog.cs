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
        public string FileName { get; private set; }
        public string RelativeInstallPath { get; private set; }
        public long ApproximateSizeBytes { get; private set; }

        private ModelDefinition(string id, string displayName, string baseModel,
            string architecture, string quantization, uint ggufFileType, string fileName,
            string relativeInstallPath, long approximateSizeBytes)
        {
            Id = id;
            DisplayName = displayName;
            BaseModel = baseModel;
            Architecture = architecture;
            Quantization = quantization;
            GgufFileType = ggufFileType;
            FileName = fileName;
            RelativeInstallPath = relativeInstallPath;
            ApproximateSizeBytes = approximateSizeBytes;
        }

        private static readonly IList<ModelDefinition> Definitions = new List<ModelDefinition>
        {
            new ModelDefinition("orbis-nano", "Orbis Nano",
                "HuggingFaceTB/SmolLM2-360M-Instruct", "llama", "Q4_K_M", 15U,
                "SmolLM2-360M-Instruct-Q4_K_M.gguf",
                Path.Combine("models", "nano", "SmolLM2-360M-Instruct-Q4_K_M.gguf"),
                271L * 1024L * 1024L),
            new ModelDefinition("orbis-lite", "Orbis Lite",
                "Qwen/Qwen3-0.6B", "qwen3", "Q4_K_M", 15U,
                "Qwen3-0.6B-Q4_K_M.gguf",
                Path.Combine("models", "lite", "Qwen3-0.6B-Q4_K_M.gguf"),
                484L * 1024L * 1024L),
            new ModelDefinition("orbis-plus", "Orbis Plus",
                "Qwen/Qwen2.5-1.5B-Instruct", "qwen2", "Q4_K_M", 15U,
                "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf",
                Path.Combine("models", "plus", "Qwen2.5-1.5B-Instruct-Q4_K_M.gguf"),
                986L * 1024L * 1024L)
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
