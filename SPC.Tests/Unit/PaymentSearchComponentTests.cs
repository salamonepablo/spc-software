extern alias SPCWEB;

using System.Net;
using System.Reflection;
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using IApiService = SPCWEB::SPC.Web.Services.IApiService;
using PaymentSearchResultDto = SPCWEB::SPC.Web.Services.Models.PaymentSearchResultDto;
using ApiService = SPCWEB::SPC.Web.Services.ApiService;
using PaymentSearchDto = SPCWEB::SPC.Web.Services.Models.PaymentSearchDto;
using PaymentSearchItemDto = SPCWEB::SPC.Web.Services.Models.PaymentSearchItemDto;
using PaymentSearchIndex = SPCWEB::SPC.Web.Components.Pages.Payments.Index;
using PaymentDetail = SPCWEB::SPC.Web.Components.Pages.Payments.Detail;

namespace SPC.Tests.Unit;

public class PaymentSearchComponentTests
{
    [Fact]
    public async Task SearchPaymentsAsync_SendsAllFiltersAndPaginationToSearchEndpoint()
    {
        var handler = new RecordingHandler();
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var service = new ApiService(httpClient, NullLogger<ApiService>.Instance);

        await service.SearchPaymentsAsync(new PaymentSearchDto
        {
            DateFrom = new DateTime(2026, 4, 1), DateTo = new DateTime(2026, 4, 30), Status = "Voided",
            CustomerId = 14, BranchId = 3, AppliesTo = "Budget", PaymentNumber = 9876, Page = 2, PageSize = 25
        });

        handler.RequestUri.Should().Be("/api/payments/search?dateFrom=2026-04-01&dateTo=2026-04-30&status=Voided&customerId=14&branchId=3&appliesTo=Budget&paymentNumber=9876&page=2&pageSize=25");
    }

    [Fact]
    public void ChangingSearchFilterResetsPageAndSearchErrorHasRetryHandler()
    {
        var component = new PaymentSearchIndex();
        var componentType = typeof(PaymentSearchIndex);
        componentType.GetField("currentPage", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, 4);

        componentType.GetMethod("FilterChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null);

        componentType.GetField("currentPage", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(component).Should().Be(1);
        componentType.GetMethod("RetrySearchAsync", BindingFlags.Instance | BindingFlags.NonPublic).Should().NotBeNull();
    }

    [Fact]
    public void DetailUrl_UsesSameOriginRelativeReturnPath_AndDetailGoBackRestoresFiltersAndPage()
    {
        const string expectedReturnPath = "/payments?dateFrom=2026-04-01&dateTo=2026-04-30&status=Voided&page=4";
        var detailUrl = (string)typeof(PaymentSearchIndex).GetMethod("BuildDetailUrl", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { $"https://example.test{expectedReturnPath}", new PaymentSearchItemDto { PaymentNumber = 9123, BranchId = 7, CustomerId = 42 } })!;
        var detailUri = new Uri(new Uri("https://example.test/"), detailUrl);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(detailUri.Query);
        var returnPath = query["returnUrl"].ToString();

        detailUrl.Should().StartWith("/payments/9123?");
        detailUri.Host.Should().Be("example.test");
        query["branchId"].ToString().Should().Be("7");
        query["customerId"].ToString().Should().Be("42");
        returnPath.Should().Be(expectedReturnPath);
        returnPath.Should().StartWith("/payments?");

        var restoredPath = (string)typeof(PaymentDetail).GetMethod("GetReturnPath", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { returnPath })!;
        restoredPath.Should().Be(expectedReturnPath);
        ((string)typeof(PaymentDetail).GetMethod("GetReturnPath", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { "https://evil.test/payments?admin=true" })!).Should().Be("/payments");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpdateUrl_WhenCurrentUriIsCanonical_DoesNotNavigate(bool includeOptionalFilters)
    {
        var target = CanonicalSearchPath(includeOptionalFilters);
        var navigation = new RecordingNavigationManager($"https://example.test{target}");
        var component = CreateSearchComponent(navigation, includeOptionalFilters);

        UpdateUrl(component);

        navigation.Navigations.Should().BeEmpty("the absolute current URI already matches the resolved relative search URL");
    }

    [Theory]
    [InlineData("/payments")]
    [InlineData("/pagos")]
    public void UpdateUrl_WhenCurrentUriDiffers_NormalizesOnceAndPreservesRelativeFiltersAndPage(string currentPath)
    {
        var navigation = new RecordingNavigationManager($"https://example.test{currentPath}");
        var component = CreateSearchComponent(navigation, includeOptionalFilters: true);

        UpdateUrl(component);
        UpdateUrl(component);

        var navigationCall = navigation.Navigations.Should().ContainSingle().Which;
        navigationCall.Uri.Should().Be(CanonicalSearchPath(includeOptionalFilters: true));
        navigationCall.Options.ReplaceHistoryEntry.Should().BeTrue();
        navigationCall.Options.ForceLoad.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NextAsync_WhenBrowserUriIsStillPageOne_DetailReturnPreservesAppliedPageAndFilters(bool editDraftFilters)
    {
        const string firstPagePath = "/payments?dateFrom=2020-01-01&dateTo=2026-10-08&status=Voided&appliesTo=Budget&customerId=14&branchId=3&paymentNumber=9876&page=1";
        var navigation = new RecordingNavigationManager($"https://example.test{firstPagePath}") { CompleteNavigation = false };
        var component = CreateSearchComponent(navigation, includeOptionalFilters: true);
        SetField(component, "dateFrom", new DateTime(2020, 1, 1));
        SetField(component, "dateTo", new DateTime(2026, 10, 8));
        SetField(component, "currentPage", 1);
        var payment = new PaymentSearchItemDto { PaymentNumber = 9876, BranchId = 3, CustomerId = 14 };
        var api = new Mock<IApiService>();
        api.Setup(service => service.SearchPaymentsAsync(It.IsAny<PaymentSearchDto>()))
            .ReturnsAsync((PaymentSearchDto request) => new PaymentSearchResultDto
            {
                DateFrom = request.DateFrom, DateTo = request.DateTo, Page = request.Page,
                PageSize = 25, TotalCount = 75, Items = new() { payment }
            });
        typeof(PaymentSearchIndex).GetProperty("Api", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, api.Object);

        await InvokeAsync(component, "LoadAsync");
        await InvokeAsync(component, "NextAsync");
        navigation.Uri.Should().Be($"https://example.test{firstPagePath}", "browser navigation has not caught up with the successful page-two search");
        api.Verify(service => service.SearchPaymentsAsync(It.Is<PaymentSearchDto>(request => request.Page == 2)), Times.Once);

        if (editDraftFilters)
        {
            SetField(component, "dateFrom", new DateTime(2026, 9, 1));
            SetField(component, "dateTo", new DateTime(2026, 9, 30));
            SetField(component, "status", "Active");
            SetField(component, "appliesTo", "Billing");
            SetField(component, "customerId", 42);
            SetField(component, "branchId", 7);
            SetField(component, "paymentNumber", 9123L);
            typeof(PaymentSearchIndex).GetMethod("FilterChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null);
        }

        var returnPath = DetailReturnPath(component, payment);
        returnPath.Should().Be(firstPagePath.Replace("page=1", "page=2"), "detail links must describe the applied results, not the stale URI or unapplied draft filters");
        ((string)typeof(PaymentDetail).GetMethod("GetReturnPath", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { returnPath })!).Should().Be(returnPath);
    }

    [Fact]
    public async Task LoadAsync_DetailReturnUsesResultPageAndServerAppliedDates()
    {
        var component = CreateSearchComponent(new RecordingNavigationManager("https://example.test/payments?page=1"), includeOptionalFilters: true);
        SetField(component, "dateFrom", null);
        SetField(component, "dateTo", null);
        var api = new Mock<IApiService>();
        api.Setup(service => service.SearchPaymentsAsync(It.IsAny<PaymentSearchDto>()))
            .ReturnsAsync(new PaymentSearchResultDto
            {
                DateFrom = new DateTime(2026, 4, 1), DateTo = new DateTime(2026, 4, 30), Page = 2, PageSize = 25
            });
        typeof(PaymentSearchIndex).GetProperty("Api", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, api.Object);

        await InvokeAsync(component, "LoadAsync");

        api.Verify(service => service.SearchPaymentsAsync(It.Is<PaymentSearchDto>(request => request.Page == 4 && request.DateFrom == null && request.DateTo == null)), Times.Once);
        DetailReturnPath(component, new PaymentSearchItemDto { PaymentNumber = 9876, BranchId = 3, CustomerId = 14 })
            .Should().Be(CanonicalSearchPath(includeOptionalFilters: true).Replace("page=4", "page=2"));
    }

    private static void SetField(PaymentSearchIndex component, string name, object? value) => typeof(PaymentSearchIndex)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, value);

    private static Task InvokeAsync(PaymentSearchIndex component, string method) => (Task)typeof(PaymentSearchIndex)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null)!;

    private static string DetailReturnPath(PaymentSearchIndex component, PaymentSearchItemDto payment)
    {
        var detailUrl = (string)typeof(PaymentSearchIndex).GetMethod("DetailUrl", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(component, new object[] { payment })!;
        return Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(new Uri("https://example.test/"), detailUrl).Query)["returnUrl"].ToString();
    }

    private static string CanonicalSearchPath(bool includeOptionalFilters) => includeOptionalFilters
        ? "/payments?dateFrom=2026-04-01&dateTo=2026-04-30&status=Voided&appliesTo=Budget&customerId=14&branchId=3&paymentNumber=9876&page=4"
        : "/payments?dateFrom=2026-04-01&dateTo=2026-04-30&status=All&appliesTo=&customerId=&branchId=&paymentNumber=&page=1";

    private static PaymentSearchIndex CreateSearchComponent(RecordingNavigationManager navigation, bool includeOptionalFilters)
    {
        var component = new PaymentSearchIndex();
        var componentType = typeof(PaymentSearchIndex);
        componentType.GetProperty("Navigation", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, navigation);
        void SetField(string name, object value) => componentType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(component, value);
        SetField("dateFrom", new DateTime(2026, 4, 1));
        SetField("dateTo", new DateTime(2026, 4, 30));
        if (includeOptionalFilters)
        {
            SetField("status", "Voided");
            SetField("appliesTo", "Budget");
            SetField("customerId", 14);
            SetField("branchId", 3);
            SetField("paymentNumber", 9876L);
            SetField("currentPage", 4);
        }
        return component;
    }

    private static void UpdateUrl(PaymentSearchIndex component) => typeof(PaymentSearchIndex)
        .GetMethod("UpdateUrl", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(component, null);

    private sealed class RecordingNavigationManager : NavigationManager
    {
        public List<(string Uri, NavigationOptions Options)> Navigations { get; } = new();
        public bool CompleteNavigation { get; init; } = true;

        public RecordingNavigationManager(string currentUri) => Initialize("https://example.test/", currentUri);

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            Navigations.Add((uri, options));
            if (CompleteNavigation)
                Uri = ToAbsoluteUri(uri).AbsoluteUri;
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public string? RequestUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri?.PathAndQuery;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"items\":[],\"totalCount\":0,\"page\":2,\"pageSize\":25}", Encoding.UTF8, "application/json")
            });
        }
    }
}
