using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.eShopWeb.ApplicationCore.Exceptions;
using Microsoft.eShopWeb.ApplicationCore.Interfaces;
using Microsoft.eShopWeb.ApplicationCore.Interfaces.Billing;
using Microsoft.eShopWeb.ApplicationCore.Services;
using NSubstitute;
using Xunit;

namespace Microsoft.eShopWeb.UnitTests.ApplicationCore.Services.SubscriptionServiceTests;

public class SubscriptionServiceTests
{
    private readonly IBillingClient _billingClient = Substitute.For<IBillingClient>();
    private readonly IPreviewTokenService _previewTokenService = Substitute.For<IPreviewTokenService>();
    private readonly IPublisher _publisher = Substitute.For<IPublisher>();
    private readonly IAppLogger<SubscriptionService> _logger = Substitute.For<IAppLogger<SubscriptionService>>();
    private readonly SubscriptionCatalogOptions _catalogOptions = new()
    {
        ProductFamilyHandle = "eshop-subscribe",
        DefaultProductHandle = "eshop-pro",
        AlternateProductHandle = "basic-plan",
        MeteredComponentHandle = "api-call"
    };

    private SubscriptionService CreateSut() => new(_billingClient, _previewTokenService, _publisher, _logger, _catalogOptions);

    private static BillingSubscription Subscription(int id = 1, string state = "active", string productHandle = "eshop-pro", string customerReference = "buyer@example.com") =>
        new(id, state, productHandle, "Pro Plan", 29900, 100, customerReference, DateTimeOffset.UtcNow.AddDays(30), false);

    [Fact]
    public async Task SubscribeAsync_WhenBuyerAlreadyHasALiveSubscription_ReturnsItAndDoesNotCreateASecondOne()
    {
        var existing = Subscription();
        _billingClient.EnsureCustomerAsync("buyer@example.com", "buyer@example.com", Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new BillingCustomer(100, "buyer@example.com", "buyer@example.com"));
        _billingClient.ListCustomerSubscriptionsAsync(100, Arg.Any<CancellationToken>())
            .Returns(new List<BillingSubscription> { existing });

        var sut = CreateSut();
        var result = await sut.SubscribeAsync("buyer@example.com", "buyer@example.com", "eshop-pro");

        Assert.Same(existing, result);
        await _billingClient.DidNotReceive().CreateSubscriptionAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _publisher.DidNotReceive().Publish(Arg.Any<INotification>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubscribeAsync_WhenBuyerHasNoLiveSubscription_CreatesOneAndPublishesActivated()
    {
        var created = Subscription();
        _billingClient.EnsureCustomerAsync("buyer@example.com", "buyer@example.com", Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new BillingCustomer(100, "buyer@example.com", "buyer@example.com"));
        _billingClient.ListCustomerSubscriptionsAsync(100, Arg.Any<CancellationToken>())
            .Returns(new List<BillingSubscription>());
        _billingClient.CreateSubscriptionAsync("buyer@example.com", "eshop-pro", Arg.Any<CancellationToken>())
            .Returns(created);

        var sut = CreateSut();
        var result = await sut.SubscribeAsync("buyer@example.com", "buyer@example.com", "eshop-pro");

        Assert.Same(created, result);
        await _publisher.Received(1).Publish(Arg.Any<INotification>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordUsageAsync_WithZeroOrNegativeQuantity_ThrowsWithoutCallingTheBillingProvider()
    {
        var sut = CreateSut();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            sut.RecordUsageAsync("buyer@example.com", false, 1, 0, null));

        await _billingClient.DidNotReceive().GetSubscriptionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await _billingClient.DidNotReceive().RecordUsageAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordUsageAsync_ForSomeoneElsesSubscription_ThrowsAccessDeniedAndNeverRecordsUsage()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>())
            .Returns(Subscription(customerReference: "someone-else@example.com"));

        var sut = CreateSut();

        await Assert.ThrowsAsync<SubscriptionAccessDeniedException>(() =>
            sut.RecordUsageAsync("buyer@example.com", false, 1, 5, null));

        await _billingClient.DidNotReceive().RecordUsageAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordUsageAsync_WhenTheConfiguredComponentIsNotMetered_ThrowsAndNeverRecordsUsage()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription());
        _billingClient.IsComponentMeteredAsync("api-call", Arg.Any<CancellationToken>()).Returns(false);

        var sut = CreateSut();

        await Assert.ThrowsAsync<BillingProviderException>(() =>
            sut.RecordUsageAsync("buyer@example.com", false, 1, 5, null));

        await _billingClient.DidNotReceive().RecordUsageAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<double>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("paused")]
    [InlineData("canceled")]
    public async Task PauseAsync_FromAStateThatIsNotActiveOrTrialing_ThrowsAndNeverCallsPause(string state)
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: state));
        var sut = CreateSut();

        await Assert.ThrowsAsync<InvalidSubscriptionStateException>(() => sut.PauseAsync("buyer@example.com", false, 1));

        await _billingClient.DidNotReceive().PauseSubscriptionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PauseAsync_FromActive_CallsPauseAndPublishesStateChanged()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "active"));
        _billingClient.PauseSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "on_hold"));

        var sut = CreateSut();
        var result = await sut.PauseAsync("buyer@example.com", false, 1);

        Assert.Equal("on_hold", result.State);
        await _publisher.Received(1).Publish(Arg.Any<INotification>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResumeAsync_WhenNotOnHold_ThrowsAndNeverCallsResume()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "active"));
        var sut = CreateSut();

        await Assert.ThrowsAsync<InvalidSubscriptionStateException>(() => sut.ResumeAsync("buyer@example.com", false, 1));

        await _billingClient.DidNotReceive().ResumeSubscriptionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CancelAsync_WhenAlreadyCanceled_ThrowsAndNeverCallsCancel()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "canceled"));
        var sut = CreateSut();

        await Assert.ThrowsAsync<InvalidSubscriptionStateException>(() =>
            sut.CancelAsync("buyer@example.com", false, 1, CancellationTiming.Immediate, null));

        await _billingClient.DidNotReceive().CancelSubscriptionAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReactivateAsync_WhenActive_ThrowsAndNeverCallsReactivate()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "active"));
        var sut = CreateSut();

        await Assert.ThrowsAsync<InvalidSubscriptionStateException>(() => sut.ReactivateAsync("buyer@example.com", false, 1));

        await _billingClient.DidNotReceive().ReactivateSubscriptionAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CommitPlanChangeAsync_WithAnInvalidOrExpiredToken_ThrowsAndNeverCommits()
    {
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "active"));
        _previewTokenService.Unprotect("bad-token").Returns((PlanChangePreview?)null);

        var sut = CreateSut();

        await Assert.ThrowsAsync<InvalidSubscriptionStateException>(() =>
            sut.CommitPlanChangeAsync("buyer@example.com", false, 1, "bad-token"));

        await _billingClient.DidNotReceive().CommitPlanChangeNowAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _billingClient.DidNotReceive().SchedulePlanChangeAtRenewalAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CommitPlanChangeAsync_WhenTheSubscriptionMovedSinceThePreviewWasTaken_ThrowsAndNeverCommits()
    {
        // Preview was taken while on 'eshop-pro'; the subscription is now on 'basic-plan' -- stale preview.
        _billingClient.GetSubscriptionAsync(1, Arg.Any<CancellationToken>()).Returns(Subscription(state: "active", productHandle: "basic-plan"));
        var preview = new PlanChangePreview(1, "eshop-pro", "eshop-pro-max", PlanChangeTiming.Now, 0, 1000, 0, 1000);
        _previewTokenService.Unprotect("stale-token").Returns(preview);

        var sut = CreateSut();

        await Assert.ThrowsAsync<InvalidSubscriptionStateException>(() =>
            sut.CommitPlanChangeAsync("buyer@example.com", false, 1, "stale-token"));

        await _billingClient.DidNotReceive().CommitPlanChangeNowAsync(Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
