// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests that classify every place of the NetTiller library that creates a <see cref="DeviceAuthenticationException"/>: the table below names each one, says whether it is a refusal by the device
/// (<see cref="DeviceAuthenticationException.IsDeviceRefusal"/>), and the scan fails for a creation site that is not in it or whose discriminator differs.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads the sources of every NetTiller project (every folder below <c>src/nettiller</c>), not a list of paths, and identifies a file by its name, so a project or a folder that moves a file keeps its rows. It finds the
/// form with the type spelled out and the target-typed form (<c>=&gt; new(MESSAGE)</c> in a member that returns the type), which a search for the constructor call misses. A site that is added without a row, for
/// example a refusal of a device type or a protocol that a resolver rejects, fails here until it is classified; the safe classification of such a site is a failure of this side, without the discriminator.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DeviceAuthenticationSiteInventoryTests
{
	/// <summary>One creation site: the file, the start of the first argument as written, and whether the site marks the exception as a refusal by the device.</summary>
	private sealed record Site(string File, string Argument, bool IsDeviceRefusal);

	/// <summary>The classification of every creation site in the sources of the library.</summary>
	private static readonly Site[] _expected =
	[
		// Refusals by the device: an attempt reached the device and it refused the credentials.
		new("SshFailureMapper.cs", "$\"Authentication to {target} failed.", IsDeviceRefusal: true),
		new("DescriptorFlows.DialogLogin.cs", "CREDENTIALS_REFUSED_MESSAGE", IsDeviceRefusal: true),
		new("DescriptorFlows.DialogLogin.cs", "CREDENTIALS_AGAIN_MESSAGE", IsDeviceRefusal: true),
		new("DescriptorFlows.DialogLogin.cs", "CREDENTIALS_AGAIN_MESSAGE", IsDeviceRefusal: true),
		new("CiscoAsaDriver.Login.cs", "LOGIN_NOT_ACCEPTED_MESSAGE", IsDeviceRefusal: true),
		new("RestConfErrorMapper.cs", "message", IsDeviceRefusal: true),
		new("NetConfTlsAlert.cs", "\"The NETCONF server refused the client certificate.\"", IsDeviceRefusal: true),

		// Not a refusal of the credentials that were given: the device closed the connection, has no password for the account, the login timed out, or the password has expired.
		new("DescriptorFlows.DialogLogin.cs", "DEVICE_CLOSED_MESSAGE", IsDeviceRefusal: false),
		new("DescriptorFlows.DialogLogin.cs", "NO_PASSWORD_MESSAGE", IsDeviceRefusal: false),
		new("DeviceSession.cs", "\"The login did not complete within the connection timeout.\"", IsDeviceRefusal: false),
		new("ExpiredPasswordMarkers.cs", "MESSAGE", IsDeviceRefusal: false),

		// A failure of this side: a user name or a secret that is not configured, or one that cannot be resolved.
		new("CiscoAsaDriver.Login.cs", "MISSING_USER_NAME_MESSAGE", IsDeviceRefusal: false),
		new("DeviceConnectionResolver.cs", "USER_NAME_REQUIRED_MESSAGE", IsDeviceRefusal: false),
		new("DeviceConnectionResolver.cs", "(acceptsPassword, acceptsPrivateKey) switch", IsDeviceRefusal: false),
		new("EndpointLeaseOpener.cs", "DeviceConnectionResolver.USER_NAME_REQUIRED_MESSAGE", IsDeviceRefusal: false),
		new("EndpointLeaseOpener.cs", "SECRET_REQUIRED_MESSAGE", IsDeviceRefusal: false),
		new("RestConfAuthentication.cs", "message", IsDeviceRefusal: false),
		new("NetConfClientCertificate.cs", "message", IsDeviceRefusal: false),
		new("SecretDecoders.cs", "UnavailableMessage(scheme, member)", IsDeviceRefusal: false),
		new("SecretDecoders.cs", "FailedMessage(scheme, member)", IsDeviceRefusal: false),
		new("SecretDecoders.cs", "NoValueMessage(scheme, member)", IsDeviceRefusal: false),
		new("SecretDecoders.cs", "TooLongMessage(scheme, member)", IsDeviceRefusal: false),
		new("SecretDecoders.cs", "NotAllowedMessage(scheme, member)", IsDeviceRefusal: false),
		new("SecretSet.cs", "secret == DriverSecret.PrivilegedModeSecret", IsDeviceRefusal: false),
		new("SshConnection.cs", "\"The device user name is not configured.", IsDeviceRefusal: false),
		new("SshConnection.cs", "\"Device authentication is not configured.", IsDeviceRefusal: false),
		new("SshConnectionContextFactory.cs", "\"The user name is not configured.\"", IsDeviceRefusal: false),
		new("SshConnectionContextFactory.cs", "\"Authentication is not configured.", IsDeviceRefusal: false),
		new("SshConnectionContextFactory.cs", "\"Failed to load the configured private key.", IsDeviceRefusal: false),
		new("SshPrivateKeyLoader.cs", "FAILED + detail", IsDeviceRefusal: false),

		// A contract scenario that plays a device which refuses the credentials.
		new("EndpointContractScenarios.Protocols.cs", "\"The device refused the credentials.\"", IsDeviceRefusal: true),

		// No attempt reached the device: a connection guard refused the attempt to protect the account from a lockout, so the exception is never counted as a refusal by the device.
		new("ConnectionGuardChain.cs", "$\"The connection was refused by a connection guard to protect the account from a lockout", IsDeviceRefusal: false),
	];

	private static string SourceRoot => Path.GetFullPath(Path.Combine(ContractSources.ProductDirectory, ".."));

	[GeneratedRegex(@"\bnew\s+DeviceAuthenticationException\s*\(", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex TypedCreation();

	[GeneratedRegex(@"\bDeviceAuthenticationException\??\s+\w+\s*[(=]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex Declaration();

	[GeneratedRegex(@"\bnew\s*\(", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex TargetTypedCreation();

	[GeneratedRegex(@"\bIsDeviceRefusal\s*=\s*true\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex RefusalInitializer();

	[GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex Whitespace();

	/// <summary>
	/// Verifies that every place that creates a <see cref="DeviceAuthenticationException"/> in the sources of the library is in the table with the discriminator the table says, and that the table names no place that is gone.
	/// </summary>
	[Fact]
	public void EveryCreationSite_IsClassifiedAsADeviceRefusalOrNot_AndNothingIsLeftUnclassified()
	{
		// Arrange
		List<Site> found = [];
		foreach (string file in Directory.EnumerateFiles(SourceRoot, "*.cs", SearchOption.AllDirectories).Where(static path => !IsBuildOutput(path)))
		{
			found.AddRange(Scan(Path.GetFileName(file), File.ReadAllText(file)));
		}

		List<Site> unmatched = [.. _expected];
		List<string> unclassified = [];

		// Act
		foreach (Site site in found)
		{
			int index = unmatched.FindIndex(row => row.File == site.File && row.IsDeviceRefusal == site.IsDeviceRefusal && site.Argument.StartsWith(row.Argument, StringComparison.Ordinal));
			if (index < 0)
			{
				unclassified.Add($"{site.File}: new DeviceAuthenticationException({Truncate(site.Argument)}) with IsDeviceRefusal={site.IsDeviceRefusal}");
			}
			else
			{
				unmatched.RemoveAt(index);
			}
		}

		// Assert
		Assert.Empty(unclassified);
		Assert.Empty(unmatched.Select(static row => $"{row.File}: {row.Argument} (IsDeviceRefusal={row.IsDeviceRefusal})"));
	}

	/// <summary>
	/// Verifies that the scan reaches the sources it is meant to: the table is not satisfied by a scan that found nothing.
	/// </summary>
	[Fact]
	public void Scan_FindsTheSitesOfEveryProjectThatRaisesTheException()
	{
		// Arrange
		string[] files = [.. _expected.Select(static row => row.File).Distinct(StringComparer.Ordinal)];

		// Act
		string[] missing = [.. files.Where(static name => !Directory.EnumerateFiles(SourceRoot, name, SearchOption.AllDirectories).Any(static path => !IsBuildOutput(path)))];

		// Assert
		Assert.Empty(missing);
		Assert.Contains("SshFailureMapper.cs", files);
	}

	/// <summary>
	/// Verifies that the scanner finds the form with the type spelled out, with and without the discriminator in the initializer, and reads the first argument whole.
	/// </summary>
	[Fact]
	public void Scanner_FindsTheSpelledOutForm_WithAndWithoutTheDiscriminator()
	{
		// Arrange
		const string SOURCE = """
			throw new DeviceAuthenticationException(REFUSED, inner) { IsDeviceRefusal = true };
			throw new DeviceAuthenticationException($"Failed ({a}, {b}).");
			throw new DeviceAuthenticationException(Pick(first, second)) { FailureKind = NetTillerFailureKind.LockoutGuard };
			""";

		// Act
		IReadOnlyList<Site> sites = Scan("Sample.cs", SOURCE);

		// Assert
		Assert.Equal(
			[
				new Site("Sample.cs", "REFUSED", IsDeviceRefusal: true),
				new Site("Sample.cs", "$\"Failed ({a}, {b}).\"", IsDeviceRefusal: false),
				new Site("Sample.cs", "Pick(first, second)", IsDeviceRefusal: false),
			],
			sites);
	}

	/// <summary>
	/// Verifies that the scanner finds the target-typed forms that a search for the constructor call misses: an expression-bodied member, a block-bodied member and a typed local.
	/// </summary>
	[Fact]
	public void Scanner_FindsTheTargetTypedForms()
	{
		// Arrange
		const string SOURCE = """
			internal static DeviceAuthenticationException Failure() => new(MESSAGE);
			private static DeviceAuthenticationException Other()
			{
				return new("fixed text") { IsDeviceRefusal = true };
			}
			DeviceAuthenticationException local = new(LOCAL_MESSAGE);
			""";

		// Act
		IReadOnlyList<Site> sites = Scan("Sample.cs", SOURCE);

		// Assert
		Assert.Equal(
			[
				new Site("Sample.cs", "MESSAGE", IsDeviceRefusal: false),
				new Site("Sample.cs", "\"fixed text\"", IsDeviceRefusal: true),
				new Site("Sample.cs", "LOCAL_MESSAGE", IsDeviceRefusal: false),
			],
			sites);
	}

	/// <summary>
	/// Verifies that the scanner ignores what is not a creation: comments and documentation, a catch clause, a type test, a parameter, and a declaration that creates nothing.
	/// </summary>
	[Fact]
	public void Scanner_IgnoresCommentsTypeTestsAndDeclarationsThatCreateNothing()
	{
		// Arrange
		const string SOURCE = """
			/// <exception cref="DeviceAuthenticationException">Thrown when new DeviceAuthenticationException(x) is unwanted.</exception>
			// throw new DeviceAuthenticationException(COMMENTED);
			catch (DeviceAuthenticationException ex) when (ex is not null) { }
			if (exception is not (DeviceCommitOutcomeUnknownException or DeviceAuthenticationException)) { }
			private static bool Check(DeviceAuthenticationException exception, int other) => exception is not null;
			DeviceAuthenticationException? existing = Lookup();
			""";

		// Act
		IReadOnlyList<Site> sites = Scan("Sample.cs", SOURCE);

		// Assert
		Assert.Empty(sites);
	}

	private static bool IsBuildOutput(string path)
	{
		string[] parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		return parts.Contains("bin", StringComparer.Ordinal) || parts.Contains("obj", StringComparer.Ordinal);
	}

	private static string Truncate(string text) => text.Length <= 80 ? text : text[..80] + "...";

	/// <summary>Finds the creation sites of the exception in a source file.</summary>
	/// <param name="fileName">The name of the file.</param>
	/// <param name="text">The text of the file.</param>
	/// <returns>The sites, in the order of the file: the spelled-out ones first, then the target-typed ones.</returns>
	private static List<Site> Scan(string fileName, string text)
	{
		string code = string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(static line => line.TrimStart().StartsWith("//", StringComparison.Ordinal) ? string.Empty : line));
		List<Site> sites = [];

		foreach (Match match in TypedCreation().Matches(code))
		{
			sites.Add(ReadSite(fileName, code, match.Index + match.Length - 1));
		}

		foreach (Match declaration in Declaration().Matches(code))
		{
			int end = code.IndexOf(';', declaration.Index);
			int length = (end < 0 ? code.Length : end) - declaration.Index;
			if (TargetTypedCreation().Match(code, declaration.Index, length) is { Success: true } created)
			{
				sites.Add(ReadSite(fileName, code, created.Index + created.Length - 1));
			}
		}

		return sites;
	}

	/// <summary>Reads the first argument of a constructor call and the initializer that follows it.</summary>
	/// <param name="fileName">The name of the file.</param>
	/// <param name="code">The code.</param>
	/// <param name="open">The index of the opening parenthesis of the call.</param>
	/// <returns>The site.</returns>
	private static Site ReadSite(string fileName, string code, int open)
	{
		int depth = 0;
		int argumentEnd = -1;
		int close = -1;
		for (int index = open; index < code.Length; index++)
		{
			char c = code[index];
			if (c == '"')
			{
				index = SkipString(code, index);
				continue;
			}

			if (c is '(' or '{' or '[')
			{
				depth++;
			}
			else if (c is ')' or '}' or ']')
			{
				depth--;
				if (depth == 0)
				{
					close = index;
					argumentEnd = argumentEnd < 0 ? index : argumentEnd;
					break;
				}
			}
			else if (c == ',' && depth == 1 && argumentEnd < 0)
			{
				argumentEnd = index;
			}
		}

		string argument = Whitespace().Replace(code[(open + 1)..argumentEnd], " ").Trim();
		string rest = code[(close + 1)..].TrimStart();
		bool refusal = false;
		if (rest.StartsWith('{'))
		{
			int closing = rest.IndexOf('}', StringComparison.Ordinal);
			refusal = RefusalInitializer().IsMatch(rest[..(closing < 0 ? rest.Length : closing)]);
		}

		return new Site(fileName, argument, refusal);
	}

	private static int SkipString(string code, int start)
	{
		int index = start + 1;
		while (index < code.Length && code[index] != '"')
		{
			index += code[index] == '\\' ? 2 : 1;
		}

		return index;
	}
}
