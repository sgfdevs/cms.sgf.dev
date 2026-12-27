using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

namespace SgfDevs.Newsletter;

public class NewsletterHelper(HttpClient client, IConfiguration configuration)
{
    private readonly string? _endpoint = configuration["SGFDevs:NewsletterEndpoint"];
    private readonly string? _listId = configuration["SGFDevs:NewsletterListId"];

    public async Task<bool> Subscribe(string email)
    {
        if (string.IsNullOrWhiteSpace(_endpoint) || string.IsNullOrWhiteSpace(_listId))
        {
            return false;
        }

        try
        {
            var payload = new { email, list_uuids = new[] { _listId } };
            using var response = await client.PostAsJsonAsync(_endpoint, payload);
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
