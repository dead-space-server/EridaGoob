// SPDX-FileCopyrightText: 2026 Lytheriia
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Content.Server._Erida.Replays;

/// <summary>
/// Minimal S3 client that uploads a file with a single PUT signed by AWS Signature Version 4.
/// </summary>
public sealed class S3Uploader(Uri endpoint, string region, string bucket, string accessKey, string secretKey)
{
    private const string Algorithm = "AWS4-HMAC-SHA256";
    private const string SignedHeaders = "host;x-amz-content-sha256;x-amz-date";

    // Replays are tens of megabytes, the default 100 second timeout is too short on a slow uplink.
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    private Uri GetObjectUrl(string key)
    {
        return new Uri($"{endpoint.Scheme}://{bucket}.{endpoint.Authority}/{EncodeKey(key)}");
    }

    /// <summary>
    /// Uploads <paramref name="path"/> as <paramref name="key"/>. Throws on a non-success response.
    /// </summary>
    public async Task UploadAsync(string path, string key, CancellationToken cancel)
    {
        string payloadHash;
        await using (var hashStream = File.OpenRead(path))
        {
            payloadHash = Hex(await SHA256.HashDataAsync(hashStream, cancel));
        }

        var url = GetObjectUrl(key);
        var now = DateTime.UtcNow;
        var amzDate = now.ToString("yyyyMMdd'T'HHmmss'Z'");
        var date = now.ToString("yyyyMMdd");
        var scope = $"{date}/{region}/s3/aws4_request";

        var canonicalRequest = string.Join('\n',
            "PUT",
            url.AbsolutePath,
            "",
            $"host:{url.Authority}",
            $"x-amz-content-sha256:{payloadHash}",
            $"x-amz-date:{amzDate}",
            "",
            SignedHeaders,
            payloadHash);

        var stringToSign = string.Join('\n',
            Algorithm,
            amzDate,
            scope,
            Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest))));

        var signingKey = Hmac(Encoding.UTF8.GetBytes("AWS4" + secretKey), date);
        signingKey = Hmac(signingKey, region);
        signingKey = Hmac(signingKey, "s3");
        signingKey = Hmac(signingKey, "aws4_request");
        var signature = Hex(Hmac(signingKey, stringToSign));

        await using var file = File.OpenRead(path);
        using var request = new HttpRequestMessage(HttpMethod.Put, url);
        request.Content = new StreamContent(file);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("Authorization",
            $"{Algorithm} Credential={accessKey}/{scope}, SignedHeaders={SignedHeaders}, Signature={signature}");

        using var response = await Http.SendAsync(request, cancel);
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancel);
        throw new HttpRequestException($"S3 returned {(int) response.StatusCode}: {body}", null, response.StatusCode);
    }

    private static string EncodeKey(string key)
    {
        return string.Join('/', key.Split('/').Select(Uri.EscapeDataString));
    }

    private static byte[] Hmac(byte[] key, string data)
    {
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));
    }

    private static string Hex(byte[] bytes)
    {
        return Convert.ToHexStringLower(bytes);
    }
}
