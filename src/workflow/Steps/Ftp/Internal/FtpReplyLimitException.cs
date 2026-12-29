// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>The server sent more on the control connection than a session reads.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Thrown in one place, with one text.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "Thrown in one place, with one text.")]
internal sealed class FtpReplyLimitException : IOException
{
	/// <summary>Creates the exception.</summary>
	public FtpReplyLimitException()
		: base("The server sent more than the step reads.")
	{
	}
}
