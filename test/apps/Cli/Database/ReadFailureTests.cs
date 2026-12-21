// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of a script that cannot be read.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReadFailureTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	[Fact]
	public async Task ApplyAsync_LaterScriptOfAGroupCannotBeRead_RunsNothingOfTheGroupAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new();

		DeploymentResult result = await new DeploymentRunner(new Unreadable(folder.Source, "extra/00002"), database).ApplyAsync([], cancellationToken);

		Assert.NotNull(result.Failure);
		Assert.Equal("extra/00002", result.Failure.Script.Id);
		Assert.False(result.Failure.OutcomeUnknown);
		Assert.IsType<IOException>(result.Failure.Interruption);
		Assert.Equal(["base/00001", "extra/00001"], result.Applied.Select(static script => script.Id));
	}

	private sealed class Unreadable(IScriptSource source, string broken) : IScriptSource
	{
		public string? ReadSchemaFile() => source.ReadSchemaFile();

		public IReadOnlyList<string> ListScripts() => source.ListScripts();

		public string ReadScript(string path) =>
			path.StartsWith(broken, StringComparison.Ordinal) ? throw new IOException("The file cannot be read.") : source.ReadScript(path);
	}
}
