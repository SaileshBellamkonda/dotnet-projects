// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Coverage;

/// <summary>
/// Tests for <see cref="BaselineSurfaces"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BaselineSurfacesTests
{
	private const string COMMITTED = "class LibType { const int Limit = 1; int One() => 1; }";

	[Fact]
	public async Task ReadAsync_ChangedAndNewFiles_GivesWhatTheRefHas()
	{
		using TemporaryRepository repository = await TemporaryRepository.CreateAsync();
		repository.WriteFile(COMMITTED, "Lib", "Code.cs");
		await repository.CommitAllAsync();
		repository.WriteFile("class LibType { const int Limit = 2; int One() => 1; }", "Lib", "Code.cs");
		repository.WriteFile("class Added { }", "Lib", "Added.cs");
		string root = WorkspacePath.Resolve(repository.Root, repository.Root);
		string code = Path.Join(root, "Lib", "Code.cs");

		Dictionary<string, string> surfaces = await BaselineSurfaces.ReadAsync(
			root, "HEAD", [code, Path.Join(root, "Lib", "Added.cs")], TestContext.Current.CancellationToken);

		KeyValuePair<string, string> surface = Assert.Single(surfaces);
		Assert.Equal(code, surface.Key);
		Assert.Equal(DeclarationSurface.Hash(COMMITTED), surface.Value);
	}
}
