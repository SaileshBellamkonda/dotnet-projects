// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative;

/// <summary>
/// Tests of the layout of the interop structures and of the width of the enumerations, which the Windows headers fix.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NativeStructLayoutTests
{
	/// <summary>
	/// Verifies that <see cref="Luid"/> has the size of the Windows <c>LUID</c>.
	/// </summary>
	[Fact]
	public void Luid_IsEightBytes() => Assert.Equal(8, Marshal.SizeOf<Luid>());

	/// <summary>
	/// Verifies that <see cref="LuidAndAttributes"/> has the size of the Windows <c>LUID_AND_ATTRIBUTES</c>, with no padding after the identifier.
	/// </summary>
	[Fact]
	public void LuidAndAttributes_IsTwelveBytes()
	{
		Assert.Equal(12, Marshal.SizeOf<LuidAndAttributes>());
		Assert.Equal(8, Marshal.OffsetOf<LuidAndAttributes>(nameof(LuidAndAttributes.Attributes)));
	}

	/// <summary>
	/// Verifies the underlying type of each enumeration that crosses the native boundary.
	/// </summary>
	/// <param name="enumeration">The enumeration.</param>
	/// <param name="underlying">The type that it is expected to have.</param>
	[Theory]
	[InlineData(typeof(NtStatus), typeof(uint))]
	[InlineData(typeof(PrivilegeAttributes), typeof(uint))]
	[InlineData(typeof(SystemInformationClass), typeof(uint))]
	[InlineData(typeof(SystemMemoryListCommand), typeof(int))]
	[InlineData(typeof(TokenAccessRights), typeof(uint))]
	public void Enumeration_HasTheExpectedUnderlyingType(Type enumeration, Type underlying) => Assert.Equal(underlying, Enum.GetUnderlyingType(enumeration));
}
