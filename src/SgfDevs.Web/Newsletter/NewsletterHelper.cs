using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace SgfDevs.Newsletter;

public class NewsletterHelper
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string? _endpoint;
    private readonly string? _listId;

    public NewsletterHelper(IConfiguration configuration, IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
        _endpoint = configuration["SGFDevs:NewsletterEndpoint"];
        _listId = configuration["SGFDevs:NewsletterListId"];
    }

    public async Task<bool> Subscribe(string email)
    {
        if (string.IsNullOrWhiteSpace(_endpoint) || string.IsNullOrWhiteSpace(_listId))
        {
            return false;
        }

        try
        {
            using var client = _httpClientFactory.CreateClient(nameof(NewsletterHelper));
            using var request = new HttpRequestMessage(HttpMethod.Post, _endpoint)
            {
                Content = JsonContent.Create(new { email, list_uuids = new[] { _listId } })
            };

            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            var result = await response.Content.ReadFromJsonAsync<SubscribeResponseDto>();
            return result?.Data == true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public class SubscribeResponseDto
    {
        public bool Data { get; set; }
    }
}
