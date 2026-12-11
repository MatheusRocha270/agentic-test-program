using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Collaudo.Runner
{
    /// <summary>
    /// Client per /chat/completions in formato OpenAI. Funziona con OpenAI, Gemini, Anthropic, Mistral,
    /// OpenRouter (endpoint OpenAI-compatibili) e con Ollama, LM Studio, vLLM, llama.cpp in locale.
    /// </summary>
    internal sealed class LlmClient
    {
        private readonly HttpClient _http;
        private readonly Options _o;
        private bool _omitTemperature;
        private bool _useMaxCompletionTokens;

        public LlmClient(Options o)
        {
            _o = o;
            _omitTemperature = o.Temperature == null;
            _http = new HttpClient { Timeout = TimeSpan.FromMinutes(o.TimeoutMinutes) };

            var key = string.IsNullOrEmpty(o.ApiKeyEnv) ? null : Environment.GetEnvironmentVariable(o.ApiKeyEnv);
            if (!string.IsNullOrEmpty(o.ApiKeyEnv) && string.IsNullOrEmpty(key))
                throw new InvalidOperationException($"La variabile d'ambiente {o.ApiKeyEnv} con la chiave API è vuota.");
            if (!string.IsNullOrEmpty(key))
                _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        }

        public JObject Chat(JArray messages, JArray tools, out JToken usage)
        {
            var url = _o.BaseUrl.TrimEnd('/') + "/chat/completions";

            for (int attempt = 1; ; attempt++)
            {
                var body = new JObject
                {
                    ["model"] = _o.Model,
                    ["messages"] = messages,
                    ["tools"] = tools,
                    ["tool_choice"] = "auto"
                };
                if (!_omitTemperature) body["temperature"] = _o.Temperature.Value;
                if (_o.MaxTokens > 0) body[_useMaxCompletionTokens ? "max_completion_tokens" : "max_tokens"] = _o.MaxTokens;

                string text;
                int status;
                try
                {
                    using (var content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                    using (var resp = _http.PostAsync(url, content).GetAwaiter().GetResult())
                    {
                        text = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                        status = (int)resp.StatusCode;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
                {
                    if (attempt >= 4) throw new IOException($"Endpoint {url} non raggiungibile: {ex.Message}", ex);
                    Thread.Sleep(5000 * attempt);
                    continue;
                }

                if (status >= 200 && status < 300)
                {
                    var json = JObject.Parse(text);
                    usage = json["usage"];
                    return json["choices"]?[0]?["message"] as JObject
                           ?? throw new InvalidDataException("Risposta senza 'choices': " + Clip(text));
                }

                // Adattamenti automatici per modelli che rifiutano alcuni parametri (es. modelli "reasoning").
                if (status == 400 && !_omitTemperature && text.IndexOf("temperature", StringComparison.OrdinalIgnoreCase) >= 0)
                { _omitTemperature = true; continue; }
                if (status == 400 && _o.MaxTokens > 0 && !_useMaxCompletionTokens && text.IndexOf("max_tokens", StringComparison.OrdinalIgnoreCase) >= 0)
                { _useMaxCompletionTokens = true; continue; }

                if ((status == 429 || status >= 500) && attempt < 5)
                {
                    Thread.Sleep(10000 * attempt);
                    continue;
                }
                throw new IOException($"HTTP {status} da {url}: {Clip(text)}");
            }
        }

        private static string Clip(string s) => s == null ? "" : s.Length <= 1500 ? s : s.Substring(0, 1500) + "…";
    }
}
