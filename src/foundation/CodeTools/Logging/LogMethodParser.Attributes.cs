// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

internal sealed partial class LogMethodParser
{
	private AttributeSettings ReadAttribute(AttributeData attribute)
	{
		AttributeSettings settings = new();
		IMethodSymbol constructor = attribute.AttributeConstructor!;

		ImmutableArrayHelper.ForEach(attribute.ConstructorArguments, (argument, index) =>
		{
			ITypeSymbol parameterType = constructor.Parameters[index].Type;

			if (SymbolEqualityComparer.Default.Equals(parameterType, _symbols.LogLevel))
			{
				settings.Level = Convert.ToInt32(argument.Value, CultureInfo.InvariantCulture);
			}
			else if (parameterType.SpecialType == SpecialType.System_Int32)
			{
				settings.EventId = Convert.ToInt32(argument.Value, CultureInfo.InvariantCulture);
				settings.EventIdIsExplicit = true;
			}
			else if (parameterType.SpecialType == SpecialType.System_String && argument.Value is string message)
			{
				settings.Message = message;
				settings.MessageProvided = true;
			}
		});

		foreach (KeyValuePair<string, TypedConstant> named in attribute.NamedArguments)
		{
			TypedConstant value = named.Value;

			switch (named.Key)
			{
				case "EventId":
					settings.EventId = Convert.ToInt32(value.Value, CultureInfo.InvariantCulture);
					settings.EventIdIsExplicit = true;
					break;
				case "EventName":
					settings.EventName = value.Value as string;
					break;
				case "Level":
					settings.Level = Convert.ToInt32(value.Value, CultureInfo.InvariantCulture);
					break;
				case "Message":
					if (value.Value is string namedMessage)
					{
						settings.Message = namedMessage;
						settings.MessageProvided = true;
					}

					break;
				case "SkipEnabledCheck":
					settings.SkipEnabledCheck = value.Value is true;
					break;
				case "ResourceKey":
					settings.ResourceKey = value.Value as string;
					break;
				default:
					break;
			}
		}

		return settings;
	}

	private sealed class AttributeSettings
	{
		public int EventId { get; set; } = -1;

		public bool EventIdIsExplicit { get; set; }

		public string? EventName { get; set; }

		public int? Level { get; set; }

		public string Message { get; set; } = string.Empty;

		/// <summary>Gets or sets a value indicating whether the attribute sets a message (an empty one counts); without one the text comes from a resx file.</summary>
		public bool MessageProvided { get; set; }

		public bool SkipEnabledCheck { get; set; }

		public string? ResourceKey { get; set; }
	}
}
