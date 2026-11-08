// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Declares the one non-parallel xUnit test collection that EVERY test class of the ContainerLab folder belongs to.
/// </summary>
/// <remarks>
/// <para>
/// A containerlab lab is expensive and the Docker daemon is shared: labs must never deploy (or run their bodies) concurrently inside this process. Every test class of the ContainerLab folder,
/// the hermetic self-tests included, therefore carries <c>[Collection(ContainerLabCollectionDefinition.NAME)]</c>, and the collection disables parallelization, so classes run one after
/// another and their class fixtures (the shared labs, see <see cref="ClabLabFixture"/>) are created and disposed one at a time. Other PROCESSES are kept apart by the machine-wide deploy lock
/// that wraps every deploy (<c>ContainerLabDeployLock</c>).
/// </para>
/// <para>
/// <c>CollectionCoverageTests</c> fails the build of any new test class that forgets the attribute.
/// </para>
/// </remarks>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers collection definitions by scanning public types.")]
public sealed class ContainerLabCollectionDefinition
{
	/// <summary>The collection name every test class of the ContainerLab folder references via <see cref="CollectionAttribute"/>.</summary>
	public const string NAME = "NetTiller ContainerLab";
}
