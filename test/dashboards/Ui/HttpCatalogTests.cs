// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpCatalogTests
{
	private static readonly Guid _id = Guid.Parse("11111111-1111-1111-1111-111111111111");

	[Theory]
	[Trait("Case", "TC-HOST-007")]
	[InlineData(HttpStatusCode.Unauthorized, DashboardStatus.SignInRequired)]
	[InlineData(HttpStatusCode.NotFound, DashboardStatus.NotFound)]
	[InlineData(HttpStatusCode.Conflict, DashboardStatus.Conflict)]
	[InlineData(HttpStatusCode.BadRequest, DashboardStatus.Invalid)]
	[InlineData(HttpStatusCode.Forbidden, DashboardStatus.Failed)]
	[InlineData(HttpStatusCode.InternalServerError, DashboardStatus.Failed)]
	public async Task Status_ShouldBeThatOfTheInProcessCatalog(HttpStatusCode code, DashboardStatus status)
	{
		using Handler handler = new(code, """{"errors":["A reason."]}""");
		using HttpClient client = new(handler) { BaseAddress = new Uri("http://host/app/") };

		DashboardResult<Dashboard> result = await new HttpDashboardCatalog(client).GetAsync(_id, Xunit.TestContext.Current.CancellationToken);

		Assert.Equal(status, result.Status);
		Assert.Equal(status == DashboardStatus.Invalid ? ["A reason."] : Array.Empty<string>(), result.Errors);
	}

	[Fact]
	[Trait("Case", "TC-HOST-007")]
	public async Task Request_ShouldCarryTheAntiForgeryHeaderBelowTheBasePath()
	{
		using Handler handler = new(HttpStatusCode.OK, "[]");
		using HttpClient client = new(handler) { BaseAddress = new Uri("http://host/app/") };

		await new HttpDashboardCatalog(client).ListAsync(Xunit.TestContext.Current.CancellationToken);

		Assert.Equal("http://host/app/_dashboards", handler.Address);
		Assert.Equal("1", handler.AntiForgery);
	}

	[Theory]
	[Trait("Case", "TC-HOST-007")]
	[InlineData("<html>sign in</html>")]
	[InlineData("null")]
	public async Task UnreadableAnswer_ShouldBeAFailure(string body)
	{
		using Handler handler = new(HttpStatusCode.OK, body);
		using HttpClient client = new(handler) { BaseAddress = new Uri("http://host/") };

		DashboardResult<IReadOnlyList<DashboardSummary>> result = await new HttpDashboardCatalog(client).ListAsync(Xunit.TestContext.Current.CancellationToken);

		Assert.Equal(DashboardStatus.Failed, result.Status);
	}

	[Fact]
	[Trait("Case", "TC-HOST-007")]
	public void BrowserCatalog_ShouldBeRegisteredForTheScreens()
	{
		ServiceCollection services = new();

		services.AddDashboardsBrowserCatalog();

		Assert.Contains(services, static service => service.ServiceType == typeof(IDashboardCatalog));
	}

	private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
	{
		public string? Address { get; private set; }

		public string? AntiForgery { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Address = request.RequestUri!.AbsoluteUri;
			AntiForgery = request.Headers.TryGetValues("X-UI-CSRF", out IEnumerable<string>? values) ? string.Join(',', values) : null;

			return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
		}
	}
}
