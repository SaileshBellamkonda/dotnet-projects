// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the persist token of a confirmed commit.</summary>
public sealed class NetConfPersistTokenTests
{
	/// <summary>256 random bits in a safe charset, never the same twice, and accepted back.</summary>
	[Fact]
	public void Create_MakesALongRandomToken()
	{
		string[] tokens = [.. Enumerable.Range(0, 100).Select(static _ => NetConfPersistToken.Create())];

		Assert.Equal(100, tokens.Distinct(StringComparer.Ordinal).Count());
		Assert.All(tokens, static token =>
		{
			Assert.Equal(43, token.Length);
			NetConfPersistToken.Validate(token);
		});
	}

	/// <summary>A token of a caller is bounded and in the safe charset; the refusal does not repeat it.</summary>
	/// <param name="token">The token.</param>
	[Theory]
	[InlineData("")]
	[InlineData("fifteen-chars-x")]
	[InlineData("sixteen-chars-<x>")]
	[InlineData("sixteen chars xx")]
	public void Validate_RefusesAnUnsafeToken(string token)
	{
		ArgumentNullException.ThrowIfNull(token);
		ArgumentException failure = Assert.Throws<ArgumentException>(() => NetConfPersistToken.Validate(token));

		if (token.Length > 0)
		{
			Assert.DoesNotContain(token, failure.Message, StringComparison.Ordinal);
		}

		_ = Assert.Throws<ArgumentException>(() => NetConfPersistToken.Validate(new string('a', 257)));
	}

	/// <summary>Neither the request nor the result shows the token in its text.</summary>
	[Fact]
	public void TheRecords_DoNotShowTheToken()
	{
		const string TOKEN = "canary-token-0123456789";

		Assert.DoesNotContain(TOKEN, new NetConfEditRequest { ConfigXml = "<a/>", PersistToken = TOKEN }.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TOKEN, new NetConfResult { PersistId = TOKEN }.ToString(), StringComparison.Ordinal);
	}
}
