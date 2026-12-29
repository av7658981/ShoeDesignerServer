using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ShoeDesigner.Business;

namespace ShoeDesigner.Api.Infrastructure;

public class OpenAiImageGenerator(HttpClient http, IConfiguration config, ILogger<OpenAiImageGenerator> logger) : IImageGenerator
{
    public async Task<byte[]> GenerateAsync(string prompt, IReadOnlyList<ImageData> references, CancellationToken ct)
    {
        var key = config["OpenAI:ApiKey"];
        if (string.IsNullOrWhiteSpace(key)) key = config["OPENAI_API_KEY"];
        if (string.IsNullOrWhiteSpace(key))
            throw new GenerationUnavailableException("Image generation is unavailable: no OpenAI API key is configured.");

        var timeout = TimeSpan.FromSeconds(config.GetValue("OpenAI:TimeoutSeconds", 180));
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/images/edits");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            var form = new MultipartFormDataContent
            {
                { new StringContent(config["OpenAI:Model"] ?? "gpt-image-2.6-sunburst"), "model" },
                { new StringContent(prompt), "prompt" }
            };
            for (var i = 0; i < references.Count; i++)
            {
                var file = new ByteArrayContent(references[i].Content);
                file.Headers.ContentType = new MediaTypeHeaderValue(references[i].MediaType);
                form.Add(file, "image[]", $"reference{i + 1}{references[i].Extension}");
            }
            request.Content = form;

            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(timeout);
            bool transient;
            try
            {
                using var response = await http.SendAsync(request, limit.Token);
                if (response.IsSuccessStatusCode)
                {
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));
                    return json.RootElement.GetProperty("data")[0].GetProperty("b64_json").GetBytesFromBase64();
                }
                logger.LogWarning("OpenAI returned status {Status}", (int)response.StatusCode);
                transient = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                logger.LogWarning("OpenAI request failed: {Type}", ex.GetType().Name);
                transient = true;
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or IndexOutOfRangeException)
            {
                throw new ImageGenerationException("OpenAI returned an unexpected response.");
            }

            if (!transient || attempt == 2) throw new ImageGenerationException("Image generation failed.");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }
}
