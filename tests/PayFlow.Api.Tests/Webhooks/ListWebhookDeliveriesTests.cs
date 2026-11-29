using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using PayFlow.Api.Tests.Auth;
using PayFlow.Api.Tests.Payments;
using PayFlow.Application.Webhooks.Queries;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;

namespace PayFlow.Api.Tests.Webhooks;

public sealed class ListWebhookDeliveriesTests(PayFlowApiFactory factory) : IClassFixture<PayFlowApiFactory>
{
    [Fact]
    public async Task ListDeliveries_PagesTenantLogsNewestFirst()
    {
        await factory.ResetDatabaseAsync();
        var authenticated = await PaymentTestClient.CreateAuthenticatedClientAsync(factory);
        var logIds = await SeedDeliveryLogsAsync(authenticated);

        var response = await authenticated.Client.GetAsync(
            "/v1/webhooks/deliveries?page=1&pageSize=2",
            CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<ListWebhookDeliveryLogsResult>(
            AuthTestClient.JsonOptions,
            CancellationToken.None);

        result!.TotalCount.Should().Be(3);
        result.TotalPages.Should().Be(2);
        result.Page.Should().Be(1);
        result.PageSize.Should().Be(2);
        result.Items.Select(item => item.DeliveryLogId)
            .Should().Equal(logIds.Newest, logIds.Middle);
    }

    [Fact]
    public async Task ListDeliveries_FailedOnly_ReturnsFailedAndPermanentlyFailed()
    {
        await factory.ResetDatabaseAsync();
        var authenticated = await PaymentTestClient.CreateAuthenticatedClientAsync(factory);
        await SeedDeliveryLogsAsync(authenticated);

        var response = await authenticated.Client.GetAsync(
            "/v1/webhooks/deliveries?failedOnly=true",
            CancellationToken.None);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<ListWebhookDeliveryLogsResult>(
            AuthTestClient.JsonOptions,
            CancellationToken.None);

        result!.TotalCount.Should().Be(2);
        result.TotalPages.Should().Be(1);
        result.Items.Select(item => item.Status)
            .Should().BeEquivalentTo(
                [WebhookDeliveryStatus.Failed, WebhookDeliveryStatus.PermanentlyFailed]);
    }

    private async Task<(Guid Oldest, Guid Middle, Guid Newest)> SeedDeliveryLogsAsync(
        AuthenticatedClient authenticated)
    {
        var endpointResponse = await authenticated.Client.PostAsJsonAsync(
            "/v1/webhooks/endpoints",
            new RegisterWebhookEndpointRequest("https://example.com/webhooks/payflow", "secret-min-16-chars"),
            AuthTestClient.JsonOptions,
            CancellationToken.None);
        var endpoint = await endpointResponse.Content.ReadFromJsonAsync<RegisterWebhookEndpointResponse>(
            AuthTestClient.JsonOptions,
            CancellationToken.None);
        var now = DateTime.UtcNow;
        var oldest = Guid.NewGuid();
        var middle = Guid.NewGuid();
        var newest = Guid.NewGuid();

        await factory.SeedAsync(async (dbContext, ct) =>
        {
            dbContext.WebhookDeliveryLogs.AddRange(
                CreateLog(oldest, endpoint!.EndpointId, authenticated.TenantId, WebhookDeliveryStatus.Delivered, now.AddMinutes(-3)),
                CreateLog(middle, endpoint.EndpointId, authenticated.TenantId, WebhookDeliveryStatus.Failed, now.AddMinutes(-2)),
                CreateLog(newest, endpoint.EndpointId, authenticated.TenantId, WebhookDeliveryStatus.PermanentlyFailed, now.AddMinutes(-1)));

            await dbContext.SaveChangesAsync(ct);
        });

        return (oldest, middle, newest);
    }

    private static WebhookDeliveryLog CreateLog(
        Guid id,
        Guid endpointId,
        Guid tenantId,
        WebhookDeliveryStatus status,
        DateTime createdAt)
    {
        return new WebhookDeliveryLog(
            id,
            endpointId,
            Guid.NewGuid(),
            tenantId,
            "payment.succeeded",
            "{\"paymentId\":\"123\"}",
            status,
            1,
            createdAt,
            null,
            status == WebhookDeliveryStatus.Delivered ? 200 : 500,
            null,
            createdAt,
            createdAt);
    }
}
