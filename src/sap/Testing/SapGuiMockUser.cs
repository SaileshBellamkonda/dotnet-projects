// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// A user of the mocked SAP system. The properties choose the logon outcome that the code under test meets.
/// </summary>
/// <remarks>
/// <para>
/// A mock without users accepts every logon that fills the logon screen.
/// </para>
/// </remarks>
public sealed class SapGuiMockUser
{
	internal SapGuiMockUser(string userName, string password)
	{
		UserName = userName;
		Password = password;
	}

	/// <summary>Gets the user name.</summary>
	/// <value>The name; compared without regard to case.</value>
	public string UserName { get; }

	/// <summary>Gets or sets the password; a successful password change updates it.</summary>
	/// <value>The password; compared exactly.</value>
	public string Password { get; set; }

	/// <summary>Gets or sets a value indicating whether the user is locked.</summary>
	/// <value><see langword="true"/> to report <see cref="SapGuiLogonStatus.UserLocked"/>.</value>
	public bool IsLocked { get; set; }

	/// <summary>Gets or sets a value indicating whether SAP asks for a new password at the logon.</summary>
	/// <value><see langword="true"/> for an initial or expired password.</value>
	public bool MustChangePassword { get; set; }

	/// <summary>Gets or sets a value indicating whether SAP refuses every new password.</summary>
	/// <value><see langword="true"/> to report <see cref="SapGuiLogonStatus.NewPasswordRejected"/>.</value>
	public bool RejectsNewPasswords { get; set; }

	/// <summary>Gets or sets a value indicating whether the password was already changed today.</summary>
	/// <value><see langword="true"/> to report <see cref="SapGuiLogonStatus.LoggedOnPasswordNotChanged"/> on a change.</value>
	public bool HasChangedPasswordToday { get; set; }

	/// <summary>Gets or sets a value indicating whether the user is already logged on elsewhere.</summary>
	/// <value><see langword="true"/> to show the multiple-logon dialog.</value>
	public bool IsLoggedOnElsewhere { get; set; }

	/// <summary>Gets or sets a value indicating whether the multiple-logon dialog offers to keep the other logons.</summary>
	/// <value>The default is <see langword="true"/>.</value>
	public bool AllowsMultipleLogons { get; set; } = true;
}
