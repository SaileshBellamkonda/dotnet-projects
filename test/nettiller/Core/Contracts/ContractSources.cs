// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Finds the source folders of the product, of these tests and of the test kit, for the tests that scan sources.
/// </summary>
/// <remarks>The folders come from the directory the build bakes into the test assembly (the <c>NetTillerCoreTestsDirectory</c> assembly metadata of the project file), so the scans do not depend on the working directory of the runner.</remarks>
internal static class ContractSources
{
	/// <summary>Gets the directory of the test project sources.</summary>
	/// <value>An absolute directory path.</value>
	/// <exception cref="DirectoryNotFoundException">The directory that the build baked into the assembly does not exist.</exception>
	internal static string TestsDirectory => SourceTree.FromAssemblyMetadata(typeof(ContractSources).Assembly, "NetTillerCoreTestsDirectory");

	/// <summary>Gets the directory of the product sources.</summary>
	/// <value>The absolute path of <c>src/nettiller/Core</c>.</value>
	internal static string ProductDirectory => Path.GetFullPath(Path.Combine(TestsDirectory, "..", "..", "..", "src", "nettiller", "Core"));

	/// <summary>Gets the directory of the test kit sources, which sits next to the directory of these tests.</summary>
	/// <value>The absolute path of <c>test/nettiller/TestKit</c>.</value>
	internal static string TestKitDirectory => Path.GetFullPath(Path.Combine(TestsDirectory, "..", "TestKit"));

	/// <summary>Reads a source file of the product.</summary>
	/// <param name="relativePath">The path below <see cref="ProductDirectory"/>, with forward slashes.</param>
	/// <returns>The text of the file.</returns>
	internal static string ReadProduct(string relativePath) => File.ReadAllText(Path.Combine(ProductDirectory, relativePath));
}
