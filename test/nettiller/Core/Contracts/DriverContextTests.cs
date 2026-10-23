// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of <see cref="DriverContext"/>: that it can be derived and used from outside the engine, and that a typical hook works against it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverContextTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static readonly ReadPattern _question = new() { Pattern = @"\[y/n\][ \t]*\z", Role = ReadPatternRole.Expect };

	private static readonly ReadPattern _refusal = new() { Pattern = @"%[ \t]*Invalid", Role = ReadPatternRole.Refusal };

	private static readonly ReadPattern _prompt = new() { Pattern = @"#[ \t]*\z", Role = ReadPatternRole.Prompt };

	/// <summary>
	/// A hook of the kind a driver overrides: commit, answer a confirmation question, and judge the reply. It uses only the public surface of the context.
	/// </summary>
	private static async Task<string> CommitWithConfirmationAsync(DriverContext context, CancellationToken cancellationToken)
	{
		await context.WriteLineAsync("commit", cancellationToken);
		DriverReadResult first = await context.ReadUntilAsync(
			new DriverRead { Patterns = [_refusal, _question], EndsAtPrompt = true, Timeout = TimeSpan.FromSeconds(30) },
			cancellationToken);

		if (first.IsRefusal)
		{
			throw new DeviceConfigException("The commit was refused.");
		}

		if (first.Matched?.Role == ReadPatternRole.Expect)
		{
			await context.WriteAsync("y", cancellationToken);
			first = await context.ReadUntilPromptAsync(cancellationToken);
		}

		return first.Text;
	}

	/// <summary>
	/// Verifies that a context can be derived outside the engine and that a hook can drive it: the writes, the reads, and the answer to a question.
	/// </summary>
	[Fact]
	public async Task Hook_AgainstADerivedContext_WritesReadsAndAnswersTheQuestion()
	{
		// Arrange
		FakeDriverContext context = new(
			VendorDescriptors.CiscoIos(),
			new DriverReadResult { Text = "Proceed? [y/n]", Matched = _question },
			new DriverReadResult { Text = "Commit complete.\nrouter#", Matched = _prompt });

		// Act
		string reply = await CommitWithConfirmationAsync(context, Ct);

		// Assert
		Assert.Equal(["line:commit", "raw:y"], context.Actions);
		Assert.Equal(2, context.Requests.Count);
		Assert.True(context.Requests[0].EndsAtPrompt);
		Assert.Equal(2, context.Requests[0].Patterns.Count);
		Assert.Equal(TimeSpan.FromSeconds(30), context.Requests[0].Timeout);
		Assert.True(context.Requests[1].EndsAtPrompt);
		Assert.Empty(context.Requests[1].Patterns);
		Assert.Null(context.Requests[1].Timeout);
		Assert.Contains("Commit complete.", reply, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a hook sees a refusal as data and turns it into its own failure.
	/// </summary>
	[Fact]
	public async Task Hook_WhenTheReadEndsOnARefusal_ThrowsTheConfigFailure()
	{
		// Arrange
		FakeDriverContext context = new(VendorDescriptors.CiscoIos(), new DriverReadResult { Text = "% Invalid input", Matched = _refusal });

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => CommitWithConfirmationAsync(context, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.Equal(["line:commit"], context.Actions);
	}

	/// <summary>
	/// Verifies that a hook types a secret by naming it, never by holding its text, and that the context reports the descriptor, the prompt, and the mode.
	/// </summary>
	[Fact]
	public async Task Context_TypesASecretByNameAndReportsTheSessionState()
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.Linux();
		FakeDriverContext context = new(descriptor);

		// Act
		await context.WriteSecretAsync(DriverSecret.PrivilegedModeSecret, Ct);
		await context.WriteSecretAsync(DriverSecret.Password, Ct);

		// Assert
		Assert.Equal(["secret:PrivilegedModeSecret", "secret:Password"], context.Actions);
		Assert.Same(descriptor, context.Descriptor);
		Assert.Equal("router#", context.CurrentPrompt);
		Assert.Equal(PlatformMode.Enable, context.Mode);
		Assert.NotNull(context.TimeProvider);
		Assert.NotNull(context.Logger);
	}

	/// <summary>
	/// Verifies that a write observes cancellation.
	/// </summary>
	[Fact]
	public async Task Write_WithACancelledToken_Throws()
	{
		// Arrange
		FakeDriverContext context = new(VendorDescriptors.Linux());
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await context.WriteLineAsync("ls", cancelled.Token));
	}

	/// <summary>
	/// Verifies that every abstract member is public and the constructor is protected, so an implementation in another assembly is possible.
	/// </summary>
	[Fact]
	public void Type_CanBeDerivedFromAnotherAssembly()
	{
		// Arrange
		Type type = typeof(DriverContext);

		// Act
		MethodInfo[] hidden = [.. type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Where(static method => method.IsAbstract && !method.IsPublic)];
		ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

		// Assert
		Assert.Empty(hidden);
		Assert.True(type.IsAbstract);
		Assert.All(constructors, static constructor => Assert.True(constructor.IsFamily));
		Assert.Contains(type.GetMethods(BindingFlags.Instance | BindingFlags.Public), static method => method.IsAbstract && method.Name == nameof(DriverContext.ReadUntilAsync));
	}
}
