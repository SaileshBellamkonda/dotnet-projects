// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.Utils.TestFixtures;

/// <summary>
/// Holds the service provider of a host with the date-time converters registered, once for all tests of a class.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Test fixture for public interface testing.")]
public sealed class DateTimeConverterTestFixture : IDisposable
{
	private readonly IHost _host;

	/// <summary>Initializes a new instance of the <see cref="DateTimeConverterTestFixture"/> class and builds its host.</summary>
	public DateTimeConverterTestFixture()
	{
		HostApplicationBuilder hostBuilder = Host.CreateApplicationBuilder();
		hostBuilder.Services.AddDateTimeConverters();

		_host = hostBuilder.Build();

		ServiceProvider = _host.Services;
	}

	/// <summary>Gets the service provider of the host.</summary>
	/// <value>The provider; it lives as long as the fixture.</value>
	public IServiceProvider ServiceProvider { get; }

	/// <summary>Disposes the host.</summary>
	public void Dispose() => _host.Dispose();
}
