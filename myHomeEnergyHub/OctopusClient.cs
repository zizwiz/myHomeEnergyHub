using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

public class OctopusClient : IDisposable
{
    private readonly HttpClient _client;

    public OctopusClient(string apiKey)
    {
        _client = new HttpClient();

        string credentials = Convert.ToBase64String(
            Encoding.ASCII.GetBytes(apiKey + ":"));

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Basic", credentials);
    }

    public async Task<ConsumptionResponse> GetConsumptionAsync(
        string url)
    {
        var allReadings = new List<ConsumptionItem>();

        string nextUrl = url;

        int totalCount = 0;
        int pageNumber = 0;

        var visitedUrls = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        while (!string.IsNullOrEmpty(nextUrl))
        {
            if (!visitedUrls.Add(nextUrl))
            {
                throw new InvalidOperationException(
                    "Octopus API returned a repeated pagination URL.");
            }

            pageNumber++;

            using (var response = await _client.GetAsync(nextUrl))
            {
                response.EnsureSuccessStatusCode();

                string json =
                    await response.Content.ReadAsStringAsync();

                var page =
                    JsonConvert.DeserializeObject<ConsumptionResponse>(
                        json);

                if (page == null)
                {
                    throw new Exception(
                        "Octopus returned an empty response.");
                }

                if (page.results == null)
                {
                    throw new Exception(
                        "Octopus returned an invalid results array.");
                }

                totalCount = page.count;

                allReadings.AddRange(page.results);

                // Get the URL for the next page.
                nextUrl = page.next;

                if (!string.IsNullOrEmpty(nextUrl))
                {
                    Uri nextUri = new Uri(
                        new Uri("https://api.octopus.energy"),
                        nextUrl);

                    if (nextUri.Scheme != Uri.UriSchemeHttps ||
                        nextUri.Host != "api.octopus.energy")
                    {
                        throw new InvalidOperationException(
                            "Unexpected pagination URL from Octopus.");
                    }

                    nextUrl = nextUri.AbsoluteUri;
                }
            }
        }

        if (allReadings.Count != totalCount)
        {
            throw new Exception(
                "Incomplete download. Expected " +
                totalCount + " readings, received " +
                allReadings.Count + ".");
        }

        return new ConsumptionResponse
        {
            count = totalCount,
            next = null,
            previous = null,
            results = allReadings.ToArray()
        };
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
public class ConsumptionResponse
{
    public int count { get; set; }

    public string next { get; set; }

    public string previous { get; set; }

    public ConsumptionItem[] results { get; set; }
}

public class ConsumptionItem
{
    public DateTime interval_start { get; set; }
    public DateTime interval_end { get; set; }
    public decimal consumption { get; set; }
}
