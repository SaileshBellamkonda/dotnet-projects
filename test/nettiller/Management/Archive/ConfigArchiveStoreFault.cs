// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The one thing that <see cref="InMemoryConfigArchiveStore"/> does wrong, so that a test can show that a scenario of the contract catches it.
/// </summary>
internal enum ConfigArchiveStoreFault
{
	/// <summary>The store keeps the contract.</summary>
	None,

	/// <summary>Stores a text that differs from the one that was added.</summary>
	ChangesTheText,

	/// <summary>Rewrites the line ends of the text.</summary>
	NormalizesLineEnds,

	/// <summary>Adds a version even when nothing changed.</summary>
	AlwaysAdds,

	/// <summary>Takes an equal hash for an equal content.</summary>
	ComparesTheHashOnly,

	/// <summary>Compares with every version and not only with the latest.</summary>
	ComparesEveryVersion,

	/// <summary>Lists the versions in the order they were added.</summary>
	ListsTheOldestFirst,

	/// <summary>Orders the versions by their capture time.</summary>
	OrdersByCaptureTime,

	/// <summary>Gives a list that changes with later adds.</summary>
	GivesALiveList,

	/// <summary>Takes device keys that differ in case for one device.</summary>
	FoldsTheKeyCase,

	/// <summary>Answers an unknown version id with the latest version.</summary>
	AnswersAnyVersionId,

	/// <summary>Names a device once for each of its sources.</summary>
	NamesADevicePerSource,

	/// <summary>Stores a text of any length.</summary>
	IgnoresTheCap,

	/// <summary>Puts the refused text into the message of the refusal.</summary>
	QuotesTheTextWhenItRefuses,

	/// <summary>Takes a blank device key and a limit below one.</summary>
	AcceptsBadArguments,

	/// <summary>Never looks at the cancellation token.</summary>
	IgnoresCancellation,
}
