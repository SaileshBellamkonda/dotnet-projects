// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

internal sealed partial class CiscoXrDriver
{
	/// <summary>The message for a confirm delay that is not above zero. It names the rule and never the value.</summary>
	private const string DELAY_NOT_POSITIVE_MESSAGE = "The confirm delay must be a number of seconds above zero.";

	/// <summary>The message for a comment with a question mark. It names the rule and never the comment.</summary>
	private const string COMMENT_HELP_KEY_MESSAGE = "A commit comment may not hold a question mark, which the router reads as a request for help.";

	/// <summary>The message for a label with a question mark. It names the rule and never the label.</summary>
	private const string LABEL_HELP_KEY_MESSAGE = "A label may not hold a question mark, which the router reads as a request for help.";

	/// <summary>The message for a label that is not one word without control characters. It names the rule and never the label.</summary>
	private const string LABEL_NOT_ONE_WORD_MESSAGE = "A label must be a single word with no control characters.";

	/// <summary>The message for a comment with a control character. It names the rule and never the comment.</summary>
	private const string COMMENT_CONTROL_CHARACTER_MESSAGE = "A commit comment may not hold a control character.";
}
