using Jarvis.Core;
using Xunit;

namespace Jarvis.Tests;

public class OllamaTests
{
    [Theory]
    [InlineData("qwen2.5:0.5b", "qwen2.5:0.5b")]
    [InlineData("qwen2.5:latest", "qwen2.5")]
    [InlineData("QWEN2.5", "qwen2.5")]
    [InlineData(" llama3.2:3b ", "llama3.2:3b")]
    public void Un_modele_installe_est_reconnu(string tag, string wanted)
    {
        Assert.True(Ollama.NamesMatch(tag, wanted));
    }

    [Theory]
    [InlineData("llama3.2:3b", "qwen2.5:0.5b")]
    [InlineData("", "qwen2.5:0.5b")]
    [InlineData(null, "qwen2.5:0.5b")]
    public void Un_autre_modele_ne_compte_pas(string? tag, string wanted)
    {
        Assert.False(Ollama.NamesMatch(tag, wanted));
    }
}
