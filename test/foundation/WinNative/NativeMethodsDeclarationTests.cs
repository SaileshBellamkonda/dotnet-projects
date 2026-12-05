// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices.Marshalling;

namespace GoldBull.WinNative;

/// <summary>
/// Tests of the <see cref="NativeMethods"/> declarations. They read the shape of the declarations by reflection, which calls no Windows function; the privilege round trip
/// calls advapi32 and is skipped on another operating system.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NativeMethodsDeclarationTests
{
	private static MethodInfo[] Declarations() => typeof(NativeMethods).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);

	private static MethodInfo Declaration(string name) => Assert.Single(Declarations(), method => method.Name == name);

	/// <summary>
	/// Verifies that every import is searched for in the system directory only, so that a library next to the application is never loaded in its place.
	/// </summary>
	[Fact]
	public void EveryImport_SearchesTheSystemDirectoryOnly()
	{
		// Arrange
		MethodInfo[] methods = Declarations();

		// Act
		string[] offenders =
		[
			.. methods
				.Where(static method => method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()?.Paths != DllImportSearchPath.System32)
				.Select(static method => method.Name),
		];

		// Assert
		Assert.NotEmpty(methods);
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that the privilege functions are imported in their wide variants.
	/// </summary>
	[Fact]
	public void PrivilegeImports_UseTheWideEntryPoints()
	{
		// Act
		string?[] entryPoints =
		[
			.. Declarations()
				.Select(static method => method.GetCustomAttribute<LibraryImportAttribute>()?.EntryPoint)
				.Where(static entryPoint => entryPoint?.StartsWith("LookupPrivilege", StringComparison.Ordinal) == true)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(["LookupPrivilegeNameW", "LookupPrivilegeValueW"], entryPoints);
	}

	/// <summary>
	/// Verifies that the privilege name lookup writes into a buffer that the caller supplies.
	/// </summary>
	[Fact]
	public void LookupPrivilegeName_TakesTheBufferFromTheCaller()
	{
		// Act
		ParameterInfo[] parameters = Declaration("LookupPrivilegeNameW").GetParameters();

		// Assert
		Assert.Equal([typeof(string), typeof(Luid).MakeByRefType(), typeof(Span<char>), typeof(uint).MakeByRefType()], parameters.Select(static parameter => parameter.ParameterType));
	}

	/// <summary>
	/// Verifies that the NTSTATUS function does not read the last Win32 error, which it does not set.
	/// </summary>
	[Fact]
	public void NtSetSystemInformation_DoesNotSetLastError()
	{
		// Act
		LibraryImportAttribute? import = Declaration("NtSetSystemInformation").GetCustomAttribute<LibraryImportAttribute>();

		// Assert
		Assert.NotNull(import);
		Assert.False(import.SetLastError);
	}

	/// <summary>
	/// Verifies that the information buffer carries no element count: its length parameter is in bytes, not in elements.
	/// </summary>
	[Fact]
	public void NtSetSystemInformation_DoesNotUseTheByteLengthAsAnElementCount()
	{
		// Act
		ParameterInfo buffer = Declaration("NtSetSystemInformation").GetParameters()[1];

		// Assert
		Assert.Equal(typeof(ReadOnlySpan<int>), buffer.ParameterType);
		Assert.Null(buffer.GetCustomAttribute<MarshalUsingAttribute>());
	}

	/// <summary>
	/// Verifies that the LUID of a privilege leads back to its name through the two calls of the name lookup: one for the size, one for the name.
	/// </summary>
	[Fact]
	public void LookupPrivilege_ValueThenName_RoundTrips()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "The privilege lookups call advapi32, which exists on Windows only.");

		// Arrange
		const string privilege = "SeDebugPrivilege";
		const int errorInsufficientBuffer = 122;
		Assert.True(NativeMethods.LookupPrivilegeValueW(null, privilege, out Luid luid));

		// Act
		uint length = 0;
		bool sized = NativeMethods.LookupPrivilegeNameW(null, in luid, [], ref length);
		int sizeError = Marshal.GetLastPInvokeError();
		char[] buffer = new char[length];
		bool named = NativeMethods.LookupPrivilegeNameW(null, in luid, buffer, ref length);

		// Assert
		Assert.False(sized);
		Assert.Equal(errorInsufficientBuffer, sizeError);
		Assert.True(named);
		Assert.Equal(privilege, new string(buffer, 0, (int)length));
	}
}
