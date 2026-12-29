// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests read the resolved endpoint, which is experimental

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="DeviceEndpointRequest"/>, <see cref="DeviceEndpointConnectContext"/> and <see cref="DeviceEndpointConnection"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceEndpointRequestTests
{
	private static readonly DeviceEndpointDescriptor _descriptor = new() { Key = "echo", DefaultPort = 7 };

	private static readonly DeviceEndpointConnect _connect = static (_, _) => throw new NotSupportedException();

	private static DeviceEndpointRequest Request(DeviceTarget? target = null) => new()
	{
		Target = target ?? new DeviceTarget("h.example.com"),
		Descriptor = _descriptor,
		Connect = _connect,
	};

	/// <summary>
	/// Verifies the values of a request that sets the required members only, and that it has no problem.
	/// </summary>
	[Fact]
	public void Request_WithRequiredMembersOnly_HasTheDefaultsAndNoProblem()
	{
		// Act
		DeviceEndpointRequest request = Request();

		// Assert
		Assert.Null(request.PoolGroup);
		Assert.False(request.Reuse);
		Assert.False(request.FailOpenOnLeaseStoreFailure);
		Assert.Empty(request.Validate());
	}

	/// <summary>
	/// Verifies that a request that sets every member to a usable value has no problem.
	/// </summary>
	[Fact]
	public void Validate_OfAFullRequest_IsEmpty()
	{
		// Arrange
		DeviceEndpointRequest request = Request(new DeviceTarget("h.example.com", 65535, "linux")) with { PoolGroup = "echo-stream", Reuse = true, FailOpenOnLeaseStoreFailure = true };

		// Act and Assert
		Assert.Empty(request.Validate());
	}

	/// <summary>
	/// Verifies that each value that breaks a rule is reported once, with the name of the member.
	/// </summary>
	/// <param name="problem">The member that the case breaks.</param>
	[Theory]
	[InlineData("Host")]
	[InlineData("Port")]
	[InlineData("DeviceType")]
	[InlineData("PoolGroup")]
	[InlineData("Reuse")]
	public void Validate_OfABrokenRequest_NamesTheMember(string problem)
	{
		// Arrange
		DeviceEndpointRequest[] broken = problem switch
		{
			"Host" => [Request(new DeviceTarget(" "))],
			"Port" => [Request(new DeviceTarget("h", 0)), Request(new DeviceTarget("h", 65536))],
			"DeviceType" => [Request(new DeviceTarget("h", DeviceType: " "))],
			"PoolGroup" => [Request() with { PoolGroup = "Stream" }, Request() with { PoolGroup = "a#b" }],
			_ => [Request() with { Reuse = true, Descriptor = new() { Key = "echo", DefaultPort = 7, GuardEveryOperation = true } }],
		};

		// Act and Assert
		Assert.All(broken, request => Assert.StartsWith(problem, Assert.Single(request.Validate()), StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an idle time of its own is taken from one second to 24 hours, the range of the pool options.
	/// </summary>
	/// <param name="milliseconds">The idle time.</param>
	/// <param name="usable">Whether it is taken.</param>
	[Theory]
	[InlineData(999, false)]
	[InlineData(1000, true)]
	[InlineData(86_400_000, true)]
	[InlineData(86_400_001, false)]
	public void Validate_OfTheIdleTimeout_TakesTheRangeOfThePool(int milliseconds, bool usable)
	{
		// Arrange
		DeviceEndpointRequest request = Request() with { IdleTimeout = TimeSpan.FromMilliseconds(milliseconds) };

		// Act
		IReadOnlyList<string> problems = request.Validate();

		// Assert
		Assert.Equal(usable ? 0 : 1, problems.Count);
		Assert.All(problems, static problem => Assert.StartsWith(nameof(DeviceEndpointRequest.IdleTimeout), problem, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a connect context hands out what it was made with and prints none of the credentials.
	/// </summary>
	[Fact]
	public void ConnectContext_HandsOutItsValues_AndPrintsNoCredential()
	{
		// Arrange
		ResolvedEndpoint endpoint = new("echo", "h.example.com", 7, "h.example.com:7", "h.example.com:7#echo", "linux", null, null);
		DeviceCredentials credentials = new("user-fake", "password-fake") { Token = "token-fake" };
		ILogger logger = NullLogger.Instance;

		// Act
		DeviceEndpointConnectContext context = new(endpoint, credentials, null, TimeSpan.FromSeconds(9), TimeProvider.System, logger);

		// Assert
		Assert.Same(endpoint, context.Endpoint);
		Assert.Same(credentials, context.Credentials);
#pragma warning disable GBNP0005 // the neutral channel contract
		Assert.Null(context.Channels);
#pragma warning restore GBNP0005
		Assert.Equal(TimeSpan.FromSeconds(9), context.ConnectionTimeout);
		Assert.Same(TimeProvider.System, context.TimeProvider);
		Assert.Same(logger, context.Logger);
		Assert.DoesNotContain("fake", context.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("fake", Request(new DeviceTarget("h", Credentials: credentials)).ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection keeps what the connect step returned.
	/// </summary>
	[Fact]
	public void Connection_KeepsTheConnectionAndTheInfo()
	{
		// Arrange
		DeviceEndpointInfo info = new() { ServerIdentity = "echo/1" };

		// Act
		DeviceEndpointConnection connection = new(InertDeviceTransport.Instance, info);

		// Assert
		Assert.Same(InertDeviceTransport.Instance, connection.Connection);
		Assert.Same(info, connection.Info);
	}
}
