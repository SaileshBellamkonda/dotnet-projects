// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The environment decoder of the sample, on its own: the scheme, the prefix that decides which variables it may read, the answers for an unset, an empty and a refused name, and cancellation. The environment is a table
/// of the test, so nothing here reads or changes the environment of the process.
/// </summary>
public sealed class EnvironmentSecretDecoderTests
{
	private const string NAME = "NETTILLER_DEVICE_PASSWORD_FAKE";

	private const string VALUE = "hunter2-test";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>An environment that is one table and remembers every name it was asked for.</summary>
	/// <param name="variables">The variables that are set; a <see langword="null"/> value is a variable that is not set.</param>
	private sealed class FakeEnvironment(IReadOnlyDictionary<string, string?> variables)
	{
		private readonly Lock _sync = new();

		private readonly List<string> _asked = [];

		public IReadOnlyList<string> Asked
		{
			get
			{
				lock (_sync)
				{
					return [.. _asked];
				}
			}
		}

		public string? Get(string name)
		{
			lock (_sync)
			{
				_asked.Add(name);
			}

			return variables.GetValueOrDefault(name);
		}
	}

	private static FakeEnvironment Environment(string? value = VALUE) => new(new Dictionary<string, string?> { [NAME] = value, ["PATH"] = "/fake/bin", ["HOME"] = "/fake/home", ["LAB_TOKEN_FAKE"] = "lab-test" });

	[Fact]
	public void Scheme_IsEnv()
	{
		EnvironmentSecretDecoder decoder = new();

		Assert.Equal("env", decoder.Scheme);
		Assert.Equal(EnvironmentSecretDecoder.SCHEME_NAME, decoder.Scheme);
		Assert.True(SchemeFollowsTheGrammar(decoder.Scheme));
	}

	[Fact]
	public async Task DecodeAsync_ForAVariableWithTheDefaultPrefix_ReturnsItsValue()
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string? decoded = await decoder.DecodeAsync(NAME, Ct);

		Assert.Equal(VALUE, decoded);
		Assert.Equal([NAME], environment.Asked);
		Assert.Equal("NETTILLER_", EnvironmentSecretDecoder.DEFAULT_PREFIX);
	}

	[Fact]
	public async Task DecodeAsync_ReturnsTheValueExactly_WithoutTrimmingIt()
	{
		FakeEnvironment environment = Environment(" p4ss word ");
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string? decoded = await decoder.DecodeAsync(NAME, Ct);

		Assert.Equal(" p4ss word ", decoded);
	}

	[Fact]
	public async Task DecodeAsync_WithAnotherPrefix_ReadsOnlyNamesThatStartWithIt()
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new("LAB_", environment.Get);

		string? inside = await decoder.DecodeAsync("LAB_TOKEN_FAKE", Ct);
		string? outside = await decoder.DecodeAsync(NAME, Ct);

		Assert.Equal("lab-test", inside);
		Assert.Null(outside);
		Assert.Equal(["LAB_TOKEN_FAKE"], environment.Asked);
	}

	[Theory]
	[InlineData("PATH")]
	[InlineData("HOME")]
	[InlineData("NETTILLER")]
	[InlineData("nettiller_device_password_fake")]
	[InlineData("XNETTILLER_DEVICE_PASSWORD_FAKE")]
	[InlineData(" NETTILLER_DEVICE_PASSWORD_FAKE")]
	[InlineData("")]
	public async Task DecodeAsync_ForANameOutsideThePrefix_ReturnsNull_WithoutAskingTheEnvironment(string reference)
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string? decoded = await decoder.DecodeAsync(reference, Ct);

		Assert.Null(decoded);
		Assert.Empty(environment.Asked);
	}

	[Theory]
	[InlineData("NETTILLER_A=B")]
	[InlineData("NETTILLER_A\0B")]
	[InlineData("NETTILLER_A\nB")]
	[InlineData("NETTILLER_A\tB")]
	public async Task DecodeAsync_ForANameThatCannotBeAVariable_ReturnsNull_WithoutAskingTheEnvironment(string reference)
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string? decoded = await decoder.DecodeAsync(reference, Ct);

		Assert.Null(decoded);
		Assert.Empty(environment.Asked);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task DecodeAsync_ForAVariableThatIsNotSetOrIsEmpty_ReturnsNull(string? value)
	{
		FakeEnvironment environment = Environment(value);
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string? decoded = await decoder.DecodeAsync(NAME, Ct);

		Assert.Null(decoded);
		Assert.Equal([NAME], environment.Asked);
	}

	[Fact]
	public async Task DecodeAsync_ForAVariableThatIsNotInTheTable_ReturnsNull()
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string? decoded = await decoder.DecodeAsync("NETTILLER_OTHER_FAKE", Ct);

		Assert.Null(decoded);
	}

	[Fact]
	public async Task DecodeAsync_WithACanceledToken_Throws_WithoutAskingTheEnvironment()
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await decoder.DecodeAsync(NAME, canceled.Token));

		Assert.Empty(environment.Asked);
	}

	[Fact]
	public async Task DecodeAsync_WithANullReference_Throws()
	{
		EnvironmentSecretDecoder decoder = new(getVariable: Environment().Get);

		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await decoder.DecodeAsync(null!, Ct));
	}

	[Fact]
	public async Task DecodeAsync_CalledByManyCallersAtOnce_AnswersEachOfThem()
	{
		FakeEnvironment environment = Environment();
		EnvironmentSecretDecoder decoder = new(getVariable: environment.Get);

		string?[] decoded = await Task.WhenAll(Enumerable.Range(0, 64).Select(async _ => await Task.Run(async () => await decoder.DecodeAsync(NAME, Ct), Ct)));

		Assert.All(decoded, static value => Assert.Equal(VALUE, value));
		Assert.Equal(64, environment.Asked.Count);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void Constructor_WithoutAPrefix_Throws(string? prefix) =>
		_ = Assert.ThrowsAny<ArgumentException>(() => new EnvironmentSecretDecoder(prefix!));

	private static bool SchemeFollowsTheGrammar(string scheme) =>
		scheme.Length is >= 1 and <= 32 && char.IsAsciiLetterLower(scheme[0]) && scheme.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');
}
