// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

// The path comes from workflow input and is not trusted. The URI class rewrites some raw paths, and a rewritten path can leave the configured address, so those
// paths are refused and every other one is joined below the address. The hosts are invented.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionRequestUriTests
{
	private const string BASE = "https://host.example/api";

	// Dot segments, as the URI class or a server that decodes again would read them.
	[Theory]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("../items")]
	[InlineData("items/..")]
	[InlineData("items/./1")]
	[InlineData("items/../1")]
	[InlineData("/../items")]
	[InlineData("..?x=1")]
	[InlineData("%2e%2e")]
	[InlineData("%2E%2E/items")]
	[InlineData(".%2e/items")]
	[InlineData("items/%2e")]
	[InlineData("%252e%252e/items")]
	[InlineData("%25252e%25252e/items")]
	[InlineData("items%2F..%2Fadmin")]
	[InlineData("items%2f%2e%2e")]
	[InlineData("items/..%2Fadmin")]
	[InlineData("items%252F..")]
	[InlineData("items%5C..%5Cadmin")]
	[InlineData("..;/admin")]
	[InlineData("items/..;x=1/admin")]
	[InlineData("%2e%2e%3Bx/admin")]
	[InlineData("..%3F/admin")]
	[InlineData("..%23x/admin")]
	[InlineData("..%20/admin")]
	[InlineData("items/%09..")]
	[InlineData("..%00/admin")]
	// Still encoded after as many decodings as are made: what it holds is not known.
	[InlineData("%252525252525252e")]
	public void Create_APathWithADotSegment_IsRefused(string path) => AssertRefused(path);

	[Theory]
	[InlineData("//other.example")]
	[InlineData("//other.example/items")]
	[InlineData("///items")]
	[InlineData("http://other.example/items")]
	[InlineData("HTTPS://other.example")]
	[InlineData("/https://other.example")]
	[InlineData("git+ssh://other.example")]
	[InlineData("\\\\other.example")]
	[InlineData("items\\1")]
	[InlineData("items?q=a\\b")]
	[InlineData("#")]
	[InlineData("items#part")]
	[InlineData("items?q=1#part")]
	public void Create_APathThatNamesAnotherPlaceOrAFragment_IsRefused(string path) => AssertRefused(path);

	// The URI class drops some of these characters and trims trailing spaces, so that what stays can be a dot segment.
	[Theory]
	[InlineData("items\n1")]
	[InlineData("items\t")]
	[InlineData("items\u0000")]
	[InlineData("items\u007f")]
	[InlineData("items\u0085")]
	[InlineData(".\u200E./admin")]
	[InlineData(".\u202E./admin")]
	[InlineData(".. ")]
	[InlineData("items ")]
	[InlineData(" ")]
	public void Create_APathWithACharacterThatTheUriClassDrops_IsRefused(string path) => AssertRefused(path);

	[Theory]
	[InlineData("items", BASE + "/items")]
	[InlineData("/items", BASE + "/items")]
	[InlineData("items/1?x=2&y=3", BASE + "/items/1?x=2&y=3")]
	[InlineData("items/", BASE + "/items/")]
	// A colon in the first segment is part of the path, not a scheme.
	[InlineData("items:batchGet", BASE + "/items:batchGet")]
	[InlineData("mailto:someone", BASE + "/mailto:someone")]
	// An encoded slash is one segment for the service, so it stays encoded.
	[InlineData("projects/group%2Fproject", BASE + "/projects/group%2Fproject")]
	[InlineData("items;v=1/2", BASE + "/items;v=1/2")]
	[InlineData(".well-known/x", BASE + "/.well-known/x")]
	[InlineData("a..b/...", BASE + "/a..b/...")]
	// The dot segment rule is about the path; a query is passed on.
	[InlineData("search?path=../x", BASE + "/search?path=../x")]
	[InlineData("search?next=https://other.example/", BASE + "/search?next=https://other.example/")]
	[InlineData("a b", BASE + "/a%20b")]
	public void Create_ARelativePath_IsJoinedBelowTheAddressWithAndWithoutItsSlash(string path, string expected)
	{
		Assert.Equal(expected, ConnectionRequestUri.Create("crm", new Uri(BASE), path).AbsoluteUri);
		Assert.Equal(expected, ConnectionRequestUri.Create("crm", new Uri(BASE + "/"), path).AbsoluteUri);
	}

	[Theory]
	[InlineData("https://host.example", "items", "https://host.example/items")]
	[InlineData("https://host.example:8443/a/b", "items", "https://host.example:8443/a/b/items")]
	// The join is that of a relative reference, which does not keep the query of the address.
	[InlineData(BASE + "?k=v", "items", BASE + "/items")]
	[InlineData(BASE, "", BASE)]
	[InlineData(BASE, "/", BASE)]
	[InlineData(BASE + "/", "", BASE + "/")]
	[InlineData(BASE + "?k=v", "", BASE + "?k=v")]
	[InlineData(BASE, "?a=1", BASE + "?a=1")]
	[InlineData(BASE, "/?a=1", BASE + "?a=1")]
	[InlineData(BASE + "/", "?a=1", BASE + "/?a=1")]
	[InlineData(BASE + "?k=v", "?a=1", BASE + "?k=v&a=1")]
	[InlineData(BASE + "?k=v%2Fw", "?a=../x", BASE + "?k=v%2Fw&a=../x")]
	public void Create_AnAddress_KeepsWhatThePathDoesNotReplace(string address, string path, string expected) =>
		Assert.Equal(expected, ConnectionRequestUri.Create("crm", new Uri(address), path).AbsoluteUri);

	// Every character of the basic plane, at the start, inside, at the end and between two dots: the path is refused, or it arrives as it was written.
	[Fact]
	public void Create_AnyCharacter_IsRefusedOrKeptAsWritten()
	{
		Uri address = new(BASE);
		List<string> rewritten = [];
		for (int code = 0; code <= char.MaxValue; code++)
		{
			char character = (char)code;
			foreach (string path in (string[])[character + "ab", "a" + character + "b", "ab" + character, "." + character + ".", "x/" + character + "/y"])
			{
				Uri result;
				try
				{
					result = ConnectionRequestUri.Create("crm", address, path);
				}
				catch (ConnectionException)
				{
					continue;
				}

				// A leading slash is taken off, which is the one change that is meant.
				string written = path is ['/', .. string rest] ? rest : path;
				string expected = written.Length == 0 ? "/api" : written[0] == '?' ? "/api" + written : "/api/" + written;
				if (Uri.UnescapeDataString(result.PathAndQuery) != expected || result.Host != address.Host)
				{
					rewritten.Add($"U+{code:X4} in {path.Length} characters");
				}
			}
		}

		Assert.Empty(rewritten.Take(20));
	}

	[Theory]
	[InlineData("a\U0001F600b")]
	[InlineData("\U000E0001..")]
	public void Create_ACharacterOutsideTheBasicPlane_IsKeptAsWritten(string path) =>
		Assert.Equal("/api/" + path, Uri.UnescapeDataString(ConnectionRequestUri.Create("crm", new Uri(BASE), path).AbsolutePath));

	// The path and the address can hold secrets, so a refusal says neither.
	[Fact]
	public void Create_ARefusedPath_ThrowsAConnectionExceptionThatNamesOnlyTheConnection()
	{
		ConnectionException exception = Assert.Throws<ConnectionException>(
			() => ConnectionRequestUri.Create("crm", new Uri("https://Zq9Host.example/Zq9Base"), "../Zq9Path"));

		Assert.Equal(("crm", ConnectionFailureReason.RequestRefused), (exception.ConnectionName, exception.Reason));
		Assert.DoesNotContain("Zq9", exception.ToString(), StringComparison.OrdinalIgnoreCase);
		Assert.Null(exception.InnerException);
	}

	[Fact]
	public void Create_AnAddressThatIsNotAbsolute_IsRefusedWithoutQuotingIt()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(
			() => ConnectionRequestUri.Create("crm", new Uri("Zq9Base", UriKind.Relative), "items"));

		Assert.DoesNotContain("Zq9", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Create_ANullArgument_IsRefused()
	{
		Uri address = new(BASE);

		_ = Assert.Throws<ArgumentNullException>(() => ConnectionRequestUri.Create(null!, address, "items"));
		_ = Assert.Throws<ArgumentNullException>(() => ConnectionRequestUri.Create("crm", null!, "items"));
		_ = Assert.Throws<ArgumentNullException>(() => ConnectionRequestUri.Create("crm", address, null!));
	}

	private static void AssertRefused(string path)
	{
		foreach (string address in (string[])[BASE, BASE + "/", BASE + "?k=v"])
		{
			ConnectionException exception = Assert.Throws<ConnectionException>(() => ConnectionRequestUri.Create("crm", new Uri(address), path));

			Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		}
	}
}
