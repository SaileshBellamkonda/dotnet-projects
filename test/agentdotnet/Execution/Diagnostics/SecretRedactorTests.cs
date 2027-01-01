// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Tests for <see cref="SecretRedactor"/>.
/// </summary>
/// <remarks>
/// Every secret is invented. The ones with a known format are put together at run time, so that no scanner takes this file
/// for a leak.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretRedactorTests
{
	private const string SECRET = "Zx9-invented.value";

	[Theory]
	[InlineData("Server=db;User Id=app;Password={0};Timeout=5")]
	[InlineData("Server=db;Pwd={0}")]
	[InlineData("Server=db;password = {0} ;")]
	[InlineData("Password=\"{0}; with a semicolon\"")]
	[InlineData("Password='{0}'")]
	[InlineData("Password={{{0};x}}")]
	[InlineData("AccountName=a;AccountKey={0};EndpointSuffix=core")]
	[InlineData("SharedAccessKeyName=k;SharedAccessKey={0}")]
	[InlineData("SharedAccessSignature={0}")]
	[InlineData("DB_PASSWORD={0}")]
	[InlineData("NUGET_API_KEY: {0}")]
	[InlineData("\"client_secret\": \"{0}\"")]
	[InlineData("ApiKey={0}")]
	[InlineData("access_token={0}")]
	[InlineData("a: Password={0}")]
	[InlineData("https://host/feed?sig={0}&sv=2")]
	[InlineData("https://host/feed?a=1&key={0}")]
	[InlineData("https://host/cb?code={0}")]
	[InlineData("https://host/o?X-Amz-Signature={0}")]
	[InlineData("https://user:{0}@host.example/v3/index.json")]
	[InlineData("git+https://{0}@host.example/repo.git")]
	[InlineData("Authorization: Bearer {0}")]
	[InlineData("authorization=Basic {0}")]
	[InlineData("\"Authorization\": \"Token {0}\"")]
	[InlineData("X-Api-Key: {0}")]
	[InlineData("X-NuGet-ApiKey: {0}")]
	[InlineData("Cookie: session={0}; other=1")]
	[InlineData("sent Bearer {0} to the server")]
	[InlineData("dotnet nuget push --api-key {0} pkg")]
	[InlineData("login --password \"{0}\"")]
	[InlineData("<add key=\"ClearTextPassword\" value=\"{0}\" />")]
	public void Redact_SecretShape_HidesTheSecret(string shape)
	{
		string text = string.Format(System.Globalization.CultureInfo.InvariantCulture, shape, SECRET);

		string redacted = SecretRedactor.Redact(text);

		Assert.DoesNotContain(SECRET, redacted, StringComparison.Ordinal);
		Assert.Contains(SecretRedactor.MARK, redacted, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ghp_", 36)]
	[InlineData("gho_", 36)]
	[InlineData("ghs_", 36)]
	[InlineData("github_pat_", 60)]
	[InlineData("AKIA", 16)]
	[InlineData("ASIA", 16)]
	[InlineData("AIza", 35)]
	[InlineData("npm_", 36)]
	[InlineData("oy2", 43)]
	[InlineData("xoxb-", 24)]
	[InlineData("sk-", 40)]
	public void Redact_KnownTokenFormat_HidesItWithoutAName(string prefix, int length)
	{
		string token = prefix + new string('A', length);
		if (prefix == "oy2")
		{
			token = prefix + new string('a', length);
		}

		string redacted = SecretRedactor.Redact("push failed for " + token + " today");

		Assert.Equal("push failed for " + SecretRedactor.MARK + " today", redacted);
	}

	[Fact]
	public void Redact_JsonWebToken_HidesIt()
	{
		string token = "eyJ" + "hbGciOiJIUzI1NiJ9" + ".eyJ" + "zdWIiOiIxIn0" + ".c2lnbmF0dXJl";

		Assert.Equal("got " + SecretRedactor.MARK, SecretRedactor.Redact("got " + token));
	}

	[Theory]
	[InlineData("-----END RSA PRIVATE KEY----- after")]
	[InlineData("")]
	public void Redact_PrivateKeyBlock_HidesTheBody(string end)
	{
		string text = "before -----BEGIN RSA PRIVATE" + " KEY-----\nMIIEowIBAAKCAQEA\nabcdef\n" + end;

		string redacted = SecretRedactor.Redact(text);

		Assert.DoesNotContain("MIIEowIBAAKCAQEA", redacted, StringComparison.Ordinal);
		Assert.DoesNotContain("abcdef", redacted, StringComparison.Ordinal);
		Assert.StartsWith("before ", redacted, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Could not load 'System.Text.Json, Version=10.0.0.0, PublicKeyToken=cc7b13ffcd2ddd51'.")]
	[InlineData("The Basic authentication scheme is not supported.")]
	[InlineData("/src/Security/TokenProvider.cs(3,5): the name 'Password' does not exist")]
	[InlineData("See https://host.example/docs?view=net-10.0&tabs=cli")]
	[InlineData("Cannot convert from 'CancellationToken' to 'string'")]
	public void Redact_OrdinaryText_IsKept(string text) => Assert.Equal(text, SecretRedactor.Redact(text));

	[Fact]
	public void Redact_ControlCharacters_AreRemovedButNotLineBreaksAndTabs()
	{
		string redacted = SecretRedactor.Redact("a\u001b[31mred\u001b[0m\u0000b\u0007\u009b\u202e\u200bc\r\n\td");

		Assert.Equal("aredbc\n\td", redacted);
	}

	[Fact]
	public void Redact_SecretSplitByInvisibleCharacters_IsHidden()
	{
		string redacted = SecretRedactor.Redact("Pass\u200bword=" + SECRET);

		Assert.DoesNotContain(SECRET, redacted, StringComparison.Ordinal);
	}

	[Fact]
	public void Redact_Twice_GivesTheSameText()
	{
		string once = SecretRedactor.Redact("Password=" + SECRET + "; Authorization: Bearer " + SECRET);

		Assert.Equal(once, SecretRedactor.Redact(once));
	}

	[Fact]
	public void Redact_VeryLongWord_Returns()
	{
		string text = new string('a', 200_000) + " Password=" + SECRET;

		Assert.DoesNotContain(SECRET, SecretRedactor.Redact(text), StringComparison.Ordinal);
	}
}
