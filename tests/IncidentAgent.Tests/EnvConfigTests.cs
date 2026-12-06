using IncidentAgent.Config;
using Xunit;

namespace IncidentAgent.Tests;

public class EnvConfigTests
{
    static string Repo
    {
        get
        {
            var d = AppContext.BaseDirectory;
            while (d != null && !File.Exists(Path.Combine(d, "appsettings.json"))) d = Path.GetDirectoryName(d);
            return d!;
        }
    }

    static string Dir(string baseJson, params (string Env, string Json)[] more)
    {
        var d = Path.Combine(Path.GetTempPath(), "cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "appsettings.json"), baseJson);
        foreach (var (e, j) in more) File.WriteAllText(Path.Combine(d, $"appsettings.{e}.json"), j);
        return d;
    }

    static readonly IReadOnlyDictionary<string, string?> NoEnv = new Dictionary<string, string?>();
    static IReadOnlyDictionary<string, string?> Env(params (string, string)[] kv) => kv.ToDictionary(x => x.Item1, x => (string?)x.Item2);

    [Fact]
    public void EnvVar_BeatsEnvironmentFile_BeatsBase()
    {
        var d = Dir("{\"Agent\":{\"MaxSteps\":20,\"Port\":1000,\"MaxCostUsd\":1.0}}", ("Staging", "{\"Agent\":{\"MaxSteps\":12,\"Port\":2000}}"));
        var cfg = AgentConfig.Load(d, "Staging", Env(("Agent:Port", "3000")));
        Assert.Equal("Staging", cfg.Environment);
        Assert.Equal(12, cfg.Agent.MaxSteps);     // environment file beats base
        Assert.Equal(1.0, cfg.Agent.MaxCostUsd);  // base survives where not overridden
        Assert.Equal(3000, cfg.Agent.Port);       // env var beats the files
    }

    [Fact]
    public void MissingEnvVar_FallsBackToAppsettings()
    {
        var d = Dir("{\"Agent\":{\"MaxSteps\":7}}");
        Assert.Equal(7, AgentConfig.Load(d, null, NoEnv).Agent.MaxSteps);
        Assert.Equal(5, AgentConfig.Load(d, null, Env(("Agent:MaxSteps", "5"))).Agent.MaxSteps);
    }

    [Fact]
    public void NoEnvironment_DoesNotReadEnvironmentFile()
    {
        var d = Dir("{\"Agent\":{\"MaxSteps\":20}}", ("Staging", "{\"Agent\":{\"MaxSteps\":1}}"));
        var cfg = AgentConfig.Load(d, null, NoEnv);
        Assert.Null(cfg.Environment);
        Assert.Equal(20, cfg.Agent.MaxSteps);
    }

    [Fact]
    public void EnvironmentName_FromDotnetEnvironment_AndExplicitWins()
    {
        Assert.Equal("Staging", AgentConfig.ResolveEnvironment(null, k => k == "DOTNET_ENVIRONMENT" ? "Staging" : null));
        Assert.Equal("Dev", AgentConfig.ResolveEnvironment("Dev", _ => "Production"));
        Assert.Null(AgentConfig.ResolveEnvironment(null, _ => null));
        var d = Dir("{}", ("Staging", "{\"Agent\":{\"MaxSteps\":4}}"));
        Assert.Equal(4, AgentConfig.Load(d, null, Env(("DOTNET_ENVIRONMENT", "Staging"))).Agent.MaxSteps);
    }

    [Theory]
    [InlineData("../x")] [InlineData("a/b")] [InlineData("a.b")] [InlineData("Staging ")]
    public void InvalidEnvironmentNames_AreRejected(string name) =>
        Assert.Throws<ArgumentException>(() => AgentConfig.Load(Repo, name, NoEnv));

    [Fact]
    public void Backends_BindNestedKeysAndDictionaries_FromFileAndEnv()
    {
        var d = Dir("{\"Backends\":{\"Metrics\":{\"Type\":\"prometheus\",\"Url\":\"http://p\",\"Queries\":{\"error_rate\":\"q1\"}}}}");
        var cfg = AgentConfig.Load(d, null, Env(("Backends:Metrics:Queries:p99", "q2"), ("Backends:Logs:Type", "loki"), ("Backends:Logs:Url", "http://l")));
        Assert.Equal("q1", cfg.Backends.Metrics.Queries["ERROR_RATE"]);   // case-insensitive
        Assert.Equal("q2", cfg.Backends.Metrics.Queries["p99"]);
        Assert.Equal("loki", cfg.Backends.Logs.Type);
        Assert.True(cfg.Backends.AnyLive);
    }

    [Fact]
    public void RealEnvironmentVariables_UseDoubleUnderscore()
    {
        var d = Dir("{\"Agent\":{\"MaxSteps\":20}}");
        System.Environment.SetEnvironmentVariable("Agent__MaxSteps", "11");
        try { Assert.Equal(11, AgentConfig.Load(d).Agent.MaxSteps); }
        finally { System.Environment.SetEnvironmentVariable("Agent__MaxSteps", null); }
        Assert.Equal(20, AgentConfig.Load(d).Agent.MaxSteps);
    }

    [Theory]
    [InlineData("{\"Agent\":{\"Port\":0}}", "Agent:Port")]
    [InlineData("{\"Agent\":{\"MaxSteps\":0}}", "MaxSteps")]
    [InlineData("{\"Agent\":{\"MaxCostUsd\":-1}}", "MaxCostUsd")]
    [InlineData("{\"Backends\":{\"Logs\":{\"Type\":\"splunk\"}}}", "Backends:Logs:Type")]
    [InlineData("{\"Backends\":{\"Metrics\":{\"Type\":\"prometheus\",\"Url\":\"http://p\"}}}", "Queries")]
    [InlineData("{\"Backends\":{\"Logs\":{\"Type\":\"elastic\",\"Url\":\"http://e\"}}}", "Index")]
    public void InvalidSettings_FailAtStartup(string json, string expected)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AgentConfig.Load(Dir(json), null, NoEnv));
        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void ShippedFiles_Bind_AndDevelopmentStaysOffline()
    {
        Assert.False(AgentConfig.Load(Repo, null, NoEnv).Backends.AnyLive);   // base is offline
        var dev = AgentConfig.Load(Repo, "Development", NoEnv);
        Assert.False(dev.Backends.AnyLive);
        Assert.Equal("Ollama", dev.Llm.Provider);                 // local model, no key needed
        Assert.Equal(0, dev.Agent.InputPricePerMTok);
        Assert.Equal(0.25, dev.Agent.MaxCostUsd);
        foreach (var name in new[] { "Staging", "Production" })
        {
            var c = AgentConfig.Load(Repo, name, NoEnv);
            Assert.True(c.Backends.AnyLive);
            Assert.NotEmpty(c.Backends.Metrics.Queries);
            Assert.All(new[] { c.Backends.Logs, c.Backends.Metrics, c.Backends.Traces }, b => Assert.False(string.IsNullOrEmpty(b.Url)));
            Assert.True(string.IsNullOrEmpty(c.Anthropic.ApiKey));   // no secrets in checked-in files
            Assert.Equal("Anthropic", c.Llm.Provider);
        }
        var prod = AgentConfig.Load(Repo, "Production", NoEnv);
        Assert.Equal(15, prod.Agent.MaxSteps); Assert.Equal(30, prod.Agent.MaxToolCallsPerMinute); Assert.Equal(0.5, prod.Agent.MaxCostUsd);
    }

    [Theory]
    [InlineData("{\"Llm\":{\"Provider\":\"Gemini\"}}", "Llm:Provider")]
    [InlineData("{\"Ollama\":{\"BaseUrl\":\"not a url\"}}", "Ollama:BaseUrl")]
    [InlineData("{\"Ollama\":{\"Model\":\"\"}}", "Ollama:Model")]
    [InlineData("{\"Anthropic\":{\"BaseUrl\":\"http://example.com/\"}}", "Anthropic:BaseUrl")]
    [InlineData("{\"Anthropic\":{\"BaseUrl\":\"ftp://x/\"}}", "Anthropic:BaseUrl")]
    public void InvalidLlmSettings_FailAtStartup(string json, string expected)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AgentConfig.Load(Dir(json), null, NoEnv));
        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void LlmDefaults_AreOllama_AndAnthropicKeyMayBeEmptyAtStartup()
    {
        var cfg = AgentConfig.Load(Dir("{}"), null, NoEnv);
        Assert.True(cfg.Llm.IsOllama);
        Assert.Equal("http://localhost:11434/", cfg.Ollama.BaseUrl);
        Assert.Null(cfg.Anthropic.ApiKey);            // validated only when a run needs it
        Assert.Equal("claude-sonnet-5-5", cfg.Anthropic.Model);
        Assert.Equal("claude-sonnet-5-5", AgentConfig.Load(Dir("{\"Llm\":{\"Provider\":\"anthropic\"}}"), null, NoEnv).ActiveModel);
    }

    [Fact]
    public void EnvVar_SelectsProviderAndSetsKey_WithoutTouchingFiles()
    {
        var d = Dir("{\"Llm\":{\"Provider\":\"Ollama\"}}");
        var cfg = AgentConfig.Load(d, null, Env(("Llm:Provider", "Anthropic"), ("Anthropic:ApiKey", "k"), ("Anthropic:Model", "m1")));
        Assert.True(cfg.Llm.IsAnthropic); Assert.Equal("k", cfg.Anthropic.ApiKey); Assert.Equal("m1", cfg.ActiveModel);
    }
}
