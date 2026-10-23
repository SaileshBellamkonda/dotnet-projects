// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerOptions.FileTransferStartTimeout"/>: its default and the rule of <see cref="NetTillerOptionsValidator"/> for it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsStartTimeoutTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		// The baseline is valid without addressing any device.
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the file transfer start timeout defaults to 30 seconds and that positive values up to int.MaxValue milliseconds are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithFileTransferStartTimeouts_AcceptsThePositiveRange()
	{
		// Act & Assert
		Assert.Equal(TimeSpan.FromSeconds(30), new NetTillerOptions().FileTransferStartTimeout);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(o => o.FileTransferStartTimeout = TimeSpan.FromMilliseconds(1)).Succeeded);
		Assert.True(Validate(o => o.FileTransferStartTimeout = TimeSpan.FromMinutes(5)).Succeeded);
		Assert.True(Validate(o => o.FileTransferStartTimeout = TimeSpan.FromMilliseconds(int.MaxValue)).Succeeded);
	}

	/// <summary>
	/// Verifies that a zero, negative, or oversized file transfer start timeout is rejected and named in the failure, prefixed with a keyed domain.
	/// </summary>
	/// <param name="milliseconds">The invalid timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(-5000)]
	[InlineData((long)int.MaxValue + 1)]
	public void Validate_WithInvalidFileTransferStartTimeout_Fails(long milliseconds)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(o => o.FileTransferStartTimeout = TimeSpan.FromMilliseconds(milliseconds));
		ValidateOptionsResult keyed = Validate(o => o.FileTransferStartTimeout = TimeSpan.FromMilliseconds(milliseconds), "lab");

		// Assert
		string failure = Assert.Single(FailuresOf(unkeyed));
		Assert.StartsWith("FileTransferStartTimeout must be positive", failure, StringComparison.Ordinal);
		Assert.StartsWith("[lab] FileTransferStartTimeout", Assert.Single(FailuresOf(keyed)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the infinite timeout is rejected for the start timeout, which must always end.
	/// </summary>
	[Fact]
	public void Validate_WithAnInfiniteFileTransferStartTimeout_Fails() =>
		Assert.StartsWith("FileTransferStartTimeout must be positive", Assert.Single(FailuresOf(Validate(o => o.FileTransferStartTimeout = Timeout.InfiniteTimeSpan))), StringComparison.Ordinal);

	/// <summary>
	/// Verifies that the start timeout may be longer than the file transfer timeout: the limit that comes first applies, and a configuration that sets a short transfer timeout is not refused.
	/// </summary>
	[Fact]
	public void Validate_WithAStartTimeoutAboveTheFileTransferTimeout_Succeeds() =>
		Assert.True(Validate(o =>
		{
			o.FileTransferTimeout = TimeSpan.FromSeconds(5);
			o.FileTransferStartTimeout = TimeSpan.FromMinutes(1);
		}).Succeeded);
}
