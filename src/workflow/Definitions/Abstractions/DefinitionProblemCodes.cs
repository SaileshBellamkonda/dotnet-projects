// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>The codes of <see cref="DefinitionProblem"/>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class DefinitionProblemCodes
{
	/// <summary>The text is not JSON.</summary>
	public const string SYNTAX = "syntax";

	/// <summary>The text is larger than a document may be.</summary>
	public const string DOCUMENT_TOO_LARGE = "documentTooLarge";

	/// <summary>Nodes or values are nested deeper than a document may nest them.</summary>
	public const string DOCUMENT_TOO_DEEP = "documentTooDeep";

	/// <summary>The document has more nodes than it may have.</summary>
	public const string TOO_MANY_NODES = "tooManyNodes";

	/// <summary>An object has the same property twice.</summary>
	public const string DUPLICATE_PROPERTY = "duplicateProperty";

	/// <summary>An object has a member that the format does not know.</summary>
	public const string UNKNOWN_MEMBER = "unknownMember";

	/// <summary>A node has a kind that the format does not know.</summary>
	public const string UNKNOWN_KIND = "unknownKind";

	/// <summary>A required member is absent.</summary>
	public const string MISSING_MEMBER = "missingMember";

	/// <summary>A member has a value of the wrong type or form.</summary>
	public const string INVALID_VALUE = "invalidValue";

	/// <summary>The document has a format version that is not supported.</summary>
	public const string UNSUPPORTED_FORMAT = "unsupportedFormat";
}
