// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;
using System.Text.RegularExpressions;

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.AspNetCore.Authorization;

using Refit;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The hand-written client has a method for every route the API maps, except the acknowledge page, and none for a route
/// the API lacks.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ClientContractParityTests
{
	[Fact]
	public async Task TheClientAndTheApi_HaveTheSameRoutes()
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(true);

		List<string> published = [.. host.Endpoints()
			.Where(static endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
				&& !endpoint.RoutePattern.RawText!.Contains("/openapi/", StringComparison.Ordinal))
			.Select(static endpoint => Normalize(endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0], endpoint.RoutePattern.RawText!))
			.Order(StringComparer.Ordinal)];
		List<string> client = [.. ClientMethods()
			.Select(static method => method.GetCustomAttributes<HttpMethodAttribute>().Single())
			.Select(static attribute => Normalize(attribute.Method.Method, attribute.Path))
			.Order(StringComparer.Ordinal)];

		Assert.True(published.Count > 40, $"Expected the whole API, found {published.Count} routes.");
		Assert.Equal(published, client);
	}

	[Fact]
	public void EveryClientMethod_TakesACancellationTokenLast()
		=> Assert.All(ClientMethods(), static method => Assert.Equal(typeof(CancellationToken), method.GetParameters()[^1].ParameterType));

	private static MethodInfo[] ClientMethods() => typeof(IOpsRotaPlusApiClient).GetMethods();

	// A route constraint and the slash of a group's root are no part of the address a caller uses.
	private static string Normalize(string method, string route)
		=> $"{method} {Constraint().Replace(route, "}").TrimEnd('/')}";

	[GeneratedRegex(":[a-z]+\\}", RegexOptions.None, 1000)]
	private static partial Regex Constraint();
}
