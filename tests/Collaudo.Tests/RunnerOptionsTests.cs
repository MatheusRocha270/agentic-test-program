using System;
using Collaudo.Runner;
using NUnit.Framework;

namespace Collaudo.Tests
{
    [TestFixture]
    public class RunnerOptionsTests
    {
        [Test]
        public void Parse_SeparaOpzioniEServerMcp()
        {
            var o = Options.Parse(new[]
            {
                "--base-url", "http://localhost:11434/v1", "--model", "qwen3:32b", "--prompt-file", "p.md",
                "--temperature", "0,2", "--vision", "true", "--system", "a.md", "--system", "b.md",
                "--", @"C:\Collaudo\bin\mcp\Collaudo.Mcp.exe", "--app", @"C:\App\x.exe"
            });

            Assert.That(o.Model, Is.EqualTo("qwen3:32b"));
            Assert.That(o.Temperature, Is.EqualTo(0.2).Within(1e-9));
            Assert.That(o.Vision, Is.True);
            Assert.That(o.SystemFiles, Is.EqualTo(new[] { "a.md", "b.md" }));
            Assert.That(o.McpCommand, Does.EndWith("Collaudo.Mcp.exe"));
            Assert.That(o.McpArgs, Is.EqualTo(new[] { "--app", @"C:\App\x.exe" }));
        }

        [Test]
        public void Parse_SenzaTemperatura_NonLaInvia()
        {
            var o = Options.Parse(new[] { "--base-url", "u", "--model", "m", "--prompt-file", "p", "--", "mcp.exe" });
            Assert.That(o.Temperature, Is.Null);
        }

        [Test]
        public void Parse_SenzaServerMcp_Errore() =>
            Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "--base-url", "u", "--model", "m", "--prompt-file", "p" }));
    }
}
