// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// The SSH and SFTP steps stay unmarked on purpose: their connection override is a host and port from input, not a connection name, so
/// the allowed connections of a definition could not govern where the credentials of the worker go.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshStepMarkTests
{
	[Fact]
	public async Task TheLibrary_DeclaresNoStepAsMarked()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		StepMarkExpectations expectations = new()
		{
			Unmarked =
			[
				"Ssh/ExecuteCommand@V1",
				"Ssh/ExecuteScript@V1",
				"Ssh/TestConnection@V1",
				"Sftp/Upload@V1",
				"Sftp/Download@V1",
				"Sftp/List@V1",
				"Sftp/Exists@V1",
				"Sftp/Move@V1",
				"Sftp/Delete@V1",
				"Sftp/CreateDirectory@V1",
			],
		};

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddSshSteps(), expectations, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}
}
