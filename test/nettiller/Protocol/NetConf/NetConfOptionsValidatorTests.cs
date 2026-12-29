// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Authentication;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the validator of <see cref="NetConfOptions"/>. The limits are a design of GoldBull; no specification sets them.
/// </summary>
[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "The tests name the values that are accepted and refused.")]
public sealed class NetConfOptionsValidatorTests
{
	private static ValidateOptionsResult Validate(NetConfOptions options, string? name = null) => new NetConfOptionsValidator().Validate(name, options);

	/// <summary>
	/// Verifies the defaults, and that they are valid.
	/// </summary>
	[Fact]
	public void Validate_OfTheDefaults_Succeeds()
	{
		// Arrange
		NetConfOptions options = new();

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(TimeSpan.FromSeconds(30), options.RequestTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), options.HelloTimeout);
		Assert.Equal(8 * 1024 * 1024, options.MaxMessageBytes);
		Assert.Equal(TimeSpan.FromMinutes(5), options.SessionIdleTimeout);
	}

	/// <summary>
	/// Verifies that each timeout has to be more than zero and at most one hour.
	/// </summary>
	/// <param name="seconds">The timeout, in seconds.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(3600, true)]
	[InlineData(3601, false)]
	public void Validate_OfATimeout_AcceptsMoreThanZeroAndAtMostOneHour(int seconds, bool valid)
	{
		TimeSpan value = TimeSpan.FromSeconds(seconds);
		(string Member, NetConfOptions Options)[] cases =
		[
			(nameof(NetConfOptions.RequestTimeout), new() { RequestTimeout = value }),
			(nameof(NetConfOptions.HelloTimeout), new() { HelloTimeout = value }),
			(nameof(NetConfOptions.SessionIdleTimeout), new() { SessionIdleTimeout = value }),
		];

		foreach ((string member, NetConfOptions options) in cases)
		{
			// Act
			ValidateOptionsResult result = Validate(options);

			// Assert
			Assert.Equal(valid, result.Succeeded);
			if (!valid)
			{
				Assert.StartsWith(member, Assert.Single(result.Failures!), StringComparison.Ordinal);
			}
		}
	}

	/// <summary>
	/// Verifies that the idle time of a session is at least one second, the least that the pool takes.
	/// </summary>
	[Fact]
	public void Validate_OfASessionIdleTimeoutUnderASecond_Fails()
	{
		// Act
		ValidateOptionsResult result = Validate(new() { SessionIdleTimeout = TimeSpan.FromMilliseconds(999) });

		// Assert
		Assert.StartsWith(nameof(NetConfOptions.SessionIdleTimeout), Assert.Single(result.Failures!), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the size of a message has to be positive and at most the ceiling.
	/// </summary>
	/// <param name="bytes">The size.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(NetConfOptions.MAX_MESSAGE_BYTES_CEILING, true)]
	[InlineData(NetConfOptions.MAX_MESSAGE_BYTES_CEILING + 1, false)]
	public void Validate_OfMaxMessageBytes_AcceptsOneToTheCeiling(int bytes, bool valid)
	{
		// Act
		ValidateOptionsResult result = Validate(new() { MaxMessageBytes = bytes });

		// Assert
		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies that every problem is reported at once and names the credential domain.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralProblems_ReportsAllOfThemForTheDomain()
	{
		// Arrange
		NetConfOptions options = new() { RequestTimeout = TimeSpan.Zero, HelloTimeout = TimeSpan.Zero, MaxMessageBytes = 0, SessionIdleTimeout = TimeSpan.Zero };

		// Act
		ValidateOptionsResult result = Validate(options, "lab");

		// Assert
		Assert.Equal(4, result.Failures!.Count());
		Assert.All(result.Failures!, static failure => Assert.StartsWith("[lab] ", failure, StringComparison.Ordinal));
	}

	// The pins are the base64 of 32 bytes: the SHA-256 of a subject public key info.
	private static string Pin(byte value) => Convert.ToBase64String(Enumerable.Repeat(value, 32).ToArray());

	private static NetConfOptions Tls(Action<NetConfTlsOptions> configure)
	{
		NetConfOptions options = new();
		configure(options.Tls);
		return options;
	}

	/// <summary>
	/// Verifies the TLS defaults: the system store without pins, TLS 1.2 or later, revocation on, no untrusted opt-in and keep-alive on.
	/// </summary>
	[Fact]
	public void Validate_OfTheTlsDefaults_Succeeds()
	{
		NetConfTlsOptions tls = new NetConfOptions().Tls;

		Assert.Equal(NetConfTrustMode.System, tls.TrustMode);
		Assert.Empty(tls.ServerCertificatePins);
		Assert.Equal(SslProtocols.Tls12, tls.MinimumProtocol);
		Assert.Null(tls.ServerName);
		Assert.True(tls.CheckRevocation);
		Assert.False(tls.AllowUntrustedServerCertificate);
		Assert.Equal(TimeSpan.FromSeconds(10), tls.HandshakeTimeout);
		Assert.True(tls.KeepAlive);
		Assert.Equal(TimeSpan.FromSeconds(30), tls.KeepAliveInterval);
	}

	/// <summary>
	/// Verifies each pairing of a trust mode with a number of pins: the system store takes none, the pinned modes need one to 16.
	/// </summary>
	/// <param name="mode">The trust mode.</param>
	/// <param name="pins">The number of pins.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(NetConfTrustMode.System, 0, true)]
	[InlineData(NetConfTrustMode.System, 1, false)]
	[InlineData(NetConfTrustMode.PinnedOnly, 0, false)]
	[InlineData(NetConfTrustMode.PinnedOnly, 1, true)]
	[InlineData(NetConfTrustMode.SystemAndPinned, 0, false)]
	[InlineData(NetConfTrustMode.SystemAndPinned, 16, true)]
	[InlineData(NetConfTrustMode.PinnedOnly, 17, false)]
	public void Validate_OfATrustModeAndItsPins_AcceptsOnlySafeCombinations(NetConfTrustMode mode, int pins, bool valid)
	{
		NetConfOptions options = Tls(tls =>
		{
			tls.TrustMode = mode;
			foreach (int index in Enumerable.Range(0, pins))
			{
				tls.ServerCertificatePins.Add(Pin((byte)index));
			}
		});

		ValidateOptionsResult result = Validate(options);

		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.StartsWith("Tls.ServerCertificatePins", Assert.Single(result.Failures!), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that a pin that is not 32 bytes of base64 is refused with a message that does not hold it.
	/// </summary>
	/// <param name="pin">The malformed pin.</param>
	[Theory]
	[InlineData("")]
	[InlineData("canary-not-base64!")]
	[InlineData("AAAA")]
	[InlineData("sha256/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
	public void Validate_OfAMalformedPin_FailsWithoutEchoingIt(string pin)
	{
		ValidateOptionsResult result = Validate(Tls(tls =>
		{
			tls.TrustMode = NetConfTrustMode.PinnedOnly;
			tls.ServerCertificatePins.Add(pin);
		}));

		string failure = Assert.Single(result.Failures!);
		Assert.StartsWith("Tls.ServerCertificatePins", failure, StringComparison.Ordinal);
		Assert.True(string.IsNullOrEmpty(pin) || !failure.Contains(pin, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the oldest version is TLS 1.2 or TLS 1.3 (RFC 7589 section 8, updated by RFC 9918); nothing older and no combination.
	/// </summary>
	/// <param name="protocol">The value.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(SslProtocols.Tls12, true)]
	[InlineData(SslProtocols.Tls13, true)]
	[InlineData(SslProtocols.None, false)]
	[InlineData(SslProtocols.Tls12 | SslProtocols.Tls13, false)]
#pragma warning disable SYSLIB0039, CA5397 // the test names the old versions to see them refused
	[InlineData(SslProtocols.Tls, false)]
	[InlineData(SslProtocols.Tls11, false)]
#pragma warning restore SYSLIB0039, CA5397
	public void Validate_OfAMinimumProtocol_AcceptsOnlyTls12AndTls13(SslProtocols protocol, bool valid) =>
		Assert.Equal(valid, Validate(Tls(tls => tls.MinimumProtocol = protocol)).Succeeded);

	/// <summary>
	/// Verifies that the untrusted opt-in is refused beside pins, and allowed with the system store.
	/// </summary>
	/// <param name="mode">The trust mode.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(NetConfTrustMode.System, true)]
	[InlineData(NetConfTrustMode.PinnedOnly, false)]
	[InlineData(NetConfTrustMode.SystemAndPinned, false)]
	public void Validate_OfTheUntrustedOptIn_NeedsTheSystemTrustMode(NetConfTrustMode mode, bool valid)
	{
		ValidateOptionsResult result = Validate(Tls(tls =>
		{
			tls.TrustMode = mode;
			tls.AllowUntrustedServerCertificate = true;
			if (mode != NetConfTrustMode.System)
			{
				tls.ServerCertificatePins.Add(Pin(1));
			}
		}));

		Assert.Equal(valid, result.Succeeded);
	}

	/// <summary>
	/// Verifies that an undefined trust mode is refused.
	/// </summary>
	[Fact]
	public void Validate_OfAnUndefinedTrustMode_Fails() =>
		Assert.StartsWith("Tls.TrustMode", Assert.Single(Validate(Tls(static tls => tls.TrustMode = (NetConfTrustMode)7)).Failures!), StringComparison.Ordinal);

	/// <summary>
	/// Verifies that the server name is a DNS name or an IP address when it is set, and that the value is not echoed.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData("router.example", true)]
	[InlineData("192.0.2.1", true)]
	[InlineData("2001:db8::1", true)]
	[InlineData("[2001:db8::1]", true)]
	[InlineData("", false)]
	[InlineData(" ", false)]
	[InlineData("canary name", false)]
	[InlineData("canary.example/path", false)]
	public void Validate_OfAServerName_AcceptsAHostNameOrAnAddress(string name, bool valid)
	{
		ValidateOptionsResult result = Validate(Tls(tls => tls.ServerName = name));

		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.DoesNotContain("canary", Assert.Single(result.Failures!), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies the bounds of the handshake time and of the keep-alive interval.
	/// </summary>
	/// <param name="seconds">The value, in seconds.</param>
	/// <param name="valid">Whether the value is accepted.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(0.5, false)]
	[InlineData(1, true)]
	[InlineData(3600, true)]
	[InlineData(3601, false)]
	public void Validate_OfTheTlsTimes_AcceptsOneSecondToAnHour(double seconds, bool valid)
	{
		TimeSpan value = TimeSpan.FromSeconds(seconds);

		Assert.Equal(valid, Validate(Tls(tls => tls.KeepAliveInterval = value)).Succeeded);
		if (seconds != 0.5)
		{
			Assert.Equal(valid, Validate(Tls(tls => tls.HandshakeTimeout = value)).Succeeded);
		}
	}

	/// <summary>
	/// Verifies that a missing instance fails.
	/// </summary>
	[Fact]
	public void Validate_OfNull_Fails() => Assert.True(Validate(null!).Failed);
}
