using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SubscriptionBilling.Application.Customers;
using SubscriptionBilling.Application.Invoices;
using SubscriptionBilling.Application.Subscriptions;
using SubscriptionBilling.Infrastructure.Persistence;
using Xunit;

namespace SubscriptionBilling.Api.Tests;

public sealed class BillingApiTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Subscribing_IssuesAnInvoice_ThatCanBePaidOnce()
    {
        var customerId = await CreateCustomerAsync();
        var subscription = await SubscribeAsync(customerId);

        var invoices = await _client.GetFromJsonAsync<List<InvoiceDto>>($"/customers/{customerId}/invoices");
        invoices.Should().ContainSingle().Which.InvoiceId.Should().Be(subscription.FirstInvoiceId);

        var payment = await PostAsync($"/invoices/{subscription.FirstInvoiceId}/pay", null, NewKey());
        payment.StatusCode.Should().Be(HttpStatusCode.OK);

        var secondPayment = await PostAsync($"/invoices/{subscription.FirstInvoiceId}/pay", null, NewKey());
        secondPayment.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RetryingWithTheSameKey_ReturnsTheOriginalResponse()
    {
        var key = NewKey();
        var body = new { name = "Acme", email = "ops@acme.test" };

        var first = await ReadAsync<CreateCustomerResponse>(await PostAsync("/customers", body, key));
        var retry = await ReadAsync<CreateCustomerResponse>(await PostAsync("/customers", body, key));

        retry.CustomerId.Should().Be(first.CustomerId);
    }

    [Fact]
    public async Task ReusingAKey_ForADifferentPayload_IsRejected()
    {
        var key = NewKey();
        await PostAsync("/customers", new { name = "Acme", email = "ops@acme.test" }, key);

        var response = await PostAsync("/customers", new { name = "Other", email = "ops@other.test" }, key);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task ReusingAKey_ForADifferentCommand_IsRejected_AndDoesNotPayTheInvoice()
    {
        var customerId = await CreateCustomerAsync();
        var key = NewKey();
        var subscription = await SubscribeAsync(customerId, key);

        var response = await PostAsync($"/invoices/{subscription.FirstInvoiceId}/pay", null, key);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var invoices = await _client.GetFromJsonAsync<List<InvoiceDto>>($"/customers/{customerId}/invoices");
        invoices.Should().ContainSingle().Which.Status.Should().Be("Issued");
    }

    [Fact]
    public async Task UnknownInvoice_Returns404()
    {
        var response = await PostAsync($"/invoices/{Guid.NewGuid()}/pay", null, NewKey());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task InvalidInput_Returns400()
    {
        var response = await PostAsync("/customers", new { name = "", email = "" }, NewKey());

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DomainEvents_AreWrittenToTheOutbox()
    {
        var subscription = await SubscribeAsync(await CreateCustomerAsync());

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var messages = await db.OutboxMessages
            .Where(m => m.Payload.Contains(subscription.SubscriptionId.ToString()))
            .ToListAsync();

        messages.Should().HaveCount(2);
        messages.Should().Contain(m => m.Type.Contains("SubscriptionActivated"));
        messages.Should().Contain(m => m.Type.Contains("InvoiceGenerated"));
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");

    private async Task<Guid> CreateCustomerAsync()
    {
        var response = await PostAsync("/customers", new { name = "Acme", email = "ops@acme.test" }, NewKey());
        return (await ReadAsync<CreateCustomerResponse>(response)).CustomerId;
    }

    private async Task<CreateSubscriptionResponse> SubscribeAsync(Guid customerId, string? key = null)
    {
        var body = new { customerId, planName = "Pro", price = 9.99m, currency = "EUR", billingCycle = "Monthly" };
        return await ReadAsync<CreateSubscriptionResponse>(await PostAsync("/subscriptions", body, key ?? NewKey()));
    }

    private Task<HttpResponseMessage> PostAsync(string url, object? body, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Add("Idempotency-Key", key);
        return _client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
