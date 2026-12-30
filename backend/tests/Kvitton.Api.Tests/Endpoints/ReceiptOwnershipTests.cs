using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Kvitton.Api.Tests.AuthFlow;
using Kvitton.Application.Identity;
using Kvitton.Application.Receipts;
using Kvitton.Domain.Receipts;

namespace Kvitton.Api.Tests.Endpoints;

public class ReceiptOwnershipTests
{
    private const string AnnasEmail = "anna@example.com";
    private const string BjornsEmail = "bjorn@example.com";
    private const string Password = "Str0ngPassword";

    private const string List = "/api/receipts";

    private const string NotFound = "receipt.not_found";

    [Fact]
    public async Task Another_users_receipt_is_not_found()
    {
        await using var two = await TwoUsers.StartAsync();

        var receipt = await two.AnnaUploadsAsync();

        two.AsBjorn();

        using (var refused = await two.Api.GetAsync($"{List}/{receipt}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
            Assert.Equal(NotFound, await AuthApiHarness.ErrorCodeAsync(refused));
        }

        two.AsAnna();

        using var served = await two.Api.GetAsync($"{List}/{receipt}");

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);

        using var document = await AuthApiHarness.ReadJsonAsync(served);

        Assert.Equal(receipt, document.RootElement.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Another_users_receipt_is_not_in_the_list()
    {
        await using var two = await TwoUsers.StartAsync();

        var receipt = await two.AnnaUploadsAsync();

        two.AsBjorn();

        using (var empty = await two.Api.GetAsync(List))
        {
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);

            using var document = await AuthApiHarness.ReadJsonAsync(empty);

            Assert.Empty(document.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(0, document.RootElement.GetProperty("totalCount").GetInt32());
        }

        two.AsAnna();

        using var hers = await two.Api.GetAsync(List);

        using var page = await AuthApiHarness.ReadJsonAsync(hers);

        var row = Assert.Single(page.RootElement.GetProperty("items").EnumerateArray());

        Assert.Equal(receipt, row.GetProperty("id").GetGuid());
        Assert.Equal(1, page.RootElement.GetProperty("totalCount").GetInt32());
    }

    [Theory]
    [InlineData("image")]
    [InlineData("thumbnail")]
    public async Task Another_users_image_is_not_served(string blob)
    {
        await using var two = await TwoUsers.StartAsync();

        var receipt = await two.AnnaUploadsAsync();

        two.AsBjorn();

        using (var refused = await two.Api.GetAsync($"{List}/{receipt}/{blob}"))
        {
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
            Assert.Equal(NotFound, await AuthApiHarness.ErrorCodeAsync(refused));

            Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
            Assert.NotEqual(two.Photograph, await refused.Content.ReadAsByteArrayAsync());
        }

        two.AsAnna();

        using var served = await two.Api.GetAsync($"{List}/{receipt}/{blob}");

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.NotEmpty(await served.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task The_reads_are_made_under_the_token_that_asked()
    {
        await using var two = await TwoUsers.StartAsync();

        var receipt = await two.AnnaUploadsAsync();

        two.AsBjorn();

        (await two.Api.GetAsync($"{List}/{receipt}/image")).Dispose();
        (await two.Api.GetAsync(List)).Dispose();

        var read = Assert.Single(two.Api.ReceiptImages.Reads);

        Assert.Equal(two.Bjorn, read.UserId);
        Assert.Equal(new ReceiptId(receipt), read.ReceiptId);

        Assert.Equal(two.Bjorn, Assert.NotNull(two.Api.Receipts.LastList).UserId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/image")]
    [InlineData("/thumbnail")]
    public async Task Somebody_elses_receipt_answers_exactly_as_one_that_never_existed(string suffix)
    {
        await using var two = await TwoUsers.StartAsync();

        var hers = await two.AnnaUploadsAsync();

        two.AsBjorn();

        var answers = new List<string>();

        foreach (var id in new[] { hers, Guid.NewGuid(), Guid.Empty })
        {
            using var response = await two.Api.GetAsync($"{List}/{id}{suffix}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

            answers.Add(await response.Content.ReadAsStringAsync());
        }

        Assert.Single(answers.Select(WithoutTraceId).Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Two_users_may_photograph_the_same_receipt()
    {
        await using var two = await TwoUsers.StartAsync();

        await two.AnnaUploadsAsync();

        two.AsBjorn();

        using (var his = await two.UploadAsync(two.Photograph))
        {
            Assert.Equal(HttpStatusCode.Created, his.StatusCode);
        }

        Assert.Equal(two.Bjorn, two.Api.Receipts.Added[^1].UserId);

        two.AsAnna();

        using var again = await two.UploadAsync(two.Photograph);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("receipt.duplicate_exact", await AuthApiHarness.ErrorCodeAsync(again));
    }

    [Fact]
    public async Task Ownership_cannot_be_asked_for_in_the_request()
    {
        await using var two = await TwoUsers.StartAsync();

        var receipt = await two.AnnaUploadsAsync();

        two.AsBjorn();

        foreach (var path in new[]
        {
            $"{List}?userId={two.Anna}",
            $"{List}/{receipt}?userId={two.Anna}",
            $"{List}/{receipt}/image?userId={two.Anna}",
            $"{List}/{receipt}/thumbnail?userId={two.Anna}",
        })
        {
            using var response = await two.Api.GetAsync(path);

            if (response.StatusCode == HttpStatusCode.OK)
            {
                using var document = await AuthApiHarness.ReadJsonAsync(response);

                Assert.Empty(document.RootElement.GetProperty("items").EnumerateArray());
            }
            else
            {
                Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task An_upload_is_filed_under_the_caller_and_not_under_whoever_it_names()
    {
        await using var two = await TwoUsers.StartAsync();

        two.AsBjorn();

        using var response = await two.UploadAsync(
            two.Photograph,
            query: $"?userId={two.Anna}",
            fields: [("userId", two.Anna.ToString())]);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        Assert.Equal(two.Bjorn, Assert.Single(two.Api.Receipts.Added).UserId);
    }

    private static string WithoutTraceId(string body)
    {
        using var document = JsonDocument.Parse(body);

        return string.Join(
            ",",
            document.RootElement
                .EnumerateObject()
                .Where(member => !string.Equals(member.Name, "traceId", StringComparison.Ordinal))
                .Select(member => $"{member.Name}={member.Value}"));
    }

    private sealed class TwoUsers : IAsyncDisposable
    {
        private readonly string _annasToken;
        private readonly string _bjornsToken;

        private TwoUsers(
            AuthApiHarness api,
            Guid anna,
            string annasToken,
            Guid bjorn,
            string bjornsToken,
            byte[] photograph)
        {
            Api = api;
            Anna = anna;
            Bjorn = bjorn;
            Photograph = photograph;
            _annasToken = annasToken;
            _bjornsToken = bjornsToken;
        }

        public AuthApiHarness Api { get; }

        public Guid Anna { get; }

        public Guid Bjorn { get; }

        public byte[] Photograph { get; }

        public static async Task<TwoUsers> StartAsync()
        {
            var api = await AuthApiHarness.StartAsync();

            var anna = api.Accounts.Add(AnnasEmail, Password, emailVerified: true, KvittonRoles.User);
            var bjorn = api.Accounts.Add(BjornsEmail, Password, emailVerified: true, KvittonRoles.User);

            (await api.LoginAsync(AnnasEmail, Password)).Dispose();

            var annasToken = api.AccessToken!;

            (await api.LoginAsync(BjornsEmail, Password)).Dispose();

            var bjornsToken = api.AccessToken!;

            Assert.NotEqual(annasToken, bjornsToken);

            return new TwoUsers(
                api,
                anna.Id,
                annasToken,
                bjorn.Id,
                bjornsToken,
                UploadPayloads.Of("png"));
        }

        public void AsAnna() => Api.AccessToken = _annasToken;

        public void AsBjorn() => Api.AccessToken = _bjornsToken;

        public async Task<Guid> AnnaUploadsAsync()
        {
            AsAnna();

            using var response = await UploadAsync(Photograph);

            response.EnsureSuccessStatusCode();

            var receipt = Assert.Single(Api.Receipts.Added);
            var image = Assert.Single(Api.ReceiptImages.Added);

            Assert.Equal(Anna, receipt.UserId);

            var hash = FileHash.Compute(image.Content);

            Api.ReceiptImages.Owner = Anna;
            Api.ReceiptImages.Image = new StoredBytes(image.Content, image.ContentType, hash);
            Api.ReceiptImages.Thumbnail = new StoredBytes(image.Thumbnail!, "image/jpeg", hash);

            Api.Receipts.Owner = Anna;

            Api.Receipts.Page = new ReceiptListPage(
                [
                    new ReceiptListItem(
                        receipt.Id,
                        receipt.Status,
                        WaitingReason: null,
                        FailureReason: null,
                        NextAutomaticRetryAtUtc: null,
                        receipt.CreatedAtUtc),
                ],
                TotalCount: 1);

            Api.Receipts.Duplicate = new ExactDuplicateMatch(
                receipt.Id,
                receipt.Status,
                receipt.CreatedAtUtc);

            return receipt.Id.Value;
        }

        public async Task<HttpResponseMessage> UploadAsync(
            byte[] bytes,
            string query = "",
            params (string Name, string Value)[] fields)
        {
            var file = new ByteArrayContent(bytes);

            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");

            var content = new MultipartFormDataContent
            {
                { file, "file", "kvitto.png" },
            };

            foreach (var (name, value) in fields)
            {
                content.Add(new StringContent(value), name);
            }

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri($"{List}{query}", UriKind.Relative))
            {
                Content = content,
            };

            return await Api.SendAsync(request);
        }

        public ValueTask DisposeAsync() => Api.DisposeAsync();
    }
}
