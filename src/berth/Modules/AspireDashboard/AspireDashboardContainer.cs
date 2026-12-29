// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.AspireDashboard;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class AspireDashboardContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="AspireDashboardContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public AspireDashboardContainer(AspireDashboardConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Aspire dashboard address.
	/// </summary>
	/// <returns>The Aspire dashboard address.</returns>
	public string GetDashboardAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(AspireDashboardBuilder.ASPIRE_DASHBOARD_HTTP_PORT)).ToString();
	}

	/// <summary>
	/// Gets the OTLP gRPC endpoint address.
	/// </summary>
	/// <returns>The OTLP gRPC endpoint address.</returns>
	public string GetOtlpGrpcAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(AspireDashboardBuilder.ASPIRE_DASHBOARD_OTLP_GRPC_PORT)).ToString();
	}

	/// <summary>
	/// Gets the OTLP HTTP endpoint address.
	/// </summary>
	/// <returns>The OTLP HTTP endpoint address.</returns>
	public string GetOtlpHttpAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(AspireDashboardBuilder.ASPIRE_DASHBOARD_OTLP_HTTP_PORT)).ToString();
	}
}
