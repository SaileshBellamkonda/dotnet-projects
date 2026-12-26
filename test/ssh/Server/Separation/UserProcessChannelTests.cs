// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The channel to the process of an account and what that process is told its programs start with.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UserProcessChannelTests
{
	/// <summary>TC-ACCOUNTS-099: a write that is not taken ends, and the channel with it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-099")]
	public async Task Send_ToASideThatTakesNoMore_EndsTheChannel()
	{
		using Stalled channel = new();
		using SshUserLink link = new(channel, TimeSpan.FromMilliseconds(100));
		CancellationToken token = TestContext.Current.CancellationToken;

		Task first = link.SendAsync(SshUserFrame.Credit, 1);
		Task second = link.SendAsync(SshUserFrame.Credit, 1);

		await Assert.ThrowsAsync<IOException>(() => first.WaitAsync(TimeSpan.FromSeconds(30), token));
		await Assert.ThrowsAsync<IOException>(() => second.WaitAsync(TimeSpan.FromSeconds(30), token));
		Assert.False(channel.CanWrite);
	}

	/// <summary>TC-ACCOUNTS-100: a session sets nothing that runs code before the program's own.</summary>
	/// <param name="name">The variable.</param>
	[Theory]
	[InlineData("LD_PRELOAD")]
	[InlineData("BASH_ENV")]
	[InlineData("BASH_FUNC_id%%")]
	[InlineData("BASH_XTRACEFD")]
	[InlineData("BASHOPTS")]
	[InlineData("SHELLOPTS")]
	[InlineData("PS4")]
	[InlineData("ENV")]
	[InlineData("IFS")]
	[InlineData("ZDOTDIR")]
	[InlineData("XDG_CONFIG_HOME")]
	[InlineData("PROMPT_COMMAND")]
	[Trait("Case", "TC-ACCOUNTS-100")]
	public void Environment_ShellControllingVariable_IsLeftOut(string name)
	{
		SshAccount account = new() { Name = "one", Id = "1000", HomeDirectory = "/", Shell = "/bin/sh", Groups = [] };

		Dictionary<string, string> variables = SshUserEnvironment.Compose(
			account,
			new Dictionary<string, string>(StringComparer.Ordinal),
			new Dictionary<string, string>(StringComparer.Ordinal) { [name] = "value", ["LANG"] = "C" });

		Assert.False(variables.ContainsKey(name));
		Assert.Equal("C", variables["LANG"]);
	}

	private sealed class Stalled : MemoryStream
	{
		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			await Task.Delay(Timeout.Infinite, cancellationToken);
	}
}
