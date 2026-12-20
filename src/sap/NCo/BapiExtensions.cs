// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.NCo.Exceptions;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Provides extension methods for BAPIs: reading their messages and running them in a transaction.
/// </summary>
public static class BapiExtensions
{
	/// <summary>The name of the parameter that holds the messages of a BAPI.</summary>
	internal const string RETURN_PARAMETER = "RETURN";

	/// <summary>
	/// Gets the messages that a BAPI returned.
	/// </summary>
	/// <param name="function">The function, after it was invoked.</param>
	/// <param name="returnParameter">The structure or table parameter that holds the messages.</param>
	/// <returns>The messages; empty when the BAPI returned none.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="function"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the function has no parameter named <paramref name="returnParameter"/>.</exception>
	public static IReadOnlyList<BapiMessage> GetBapiMessages(this IRfcFunction function, string returnParameter = RETURN_PARAMETER)
	{
		ArgumentNullException.ThrowIfNull(function);
		RfcParameterMetadata parameter = GetReturnParameter(function, returnParameter);

		List<BapiMessage> messages = [];
		if (parameter.Direction == RfcDirection.TABLES || parameter.DataType == RfcDataType.TABLE)
		{
			foreach (IRfcStructure row in function.GetTable(returnParameter))
			{
				AddMessage(messages, row);
			}
		}
		else
		{
			AddMessage(messages, function.GetStructure(returnParameter));
		}

		return messages;
	}

	/// <summary>
	/// Throws when a BAPI returned an error or abort message.
	/// </summary>
	/// <param name="function">The function, after it was invoked.</param>
	/// <param name="returnParameter">The structure or table parameter that holds the messages.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="function"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the function has no parameter named <paramref name="returnParameter"/>.</exception>
	/// <exception cref="BapiException">Thrown when a message has the type <c>E</c> or <c>A</c>.</exception>
	public static void ThrowIfBapiError(this IRfcFunction function, string returnParameter = RETURN_PARAMETER)
	{
		IReadOnlyList<BapiMessage> messages = function.GetBapiMessages(returnParameter);
		if (messages.Any(static message => message.IsError))
		{
			throw new BapiException(function.Metadata.Name, messages);
		}
	}

	/// <summary>
	/// Starts a stateful session in which BAPIs are called and then committed together.
	/// </summary>
	/// <param name="destination">The RFC destination.</param>
	/// <returns>The transaction. Dispose it on the thread that started it; without <see cref="BapiTransaction.Commit"/> it is rolled back.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
	public static BapiTransaction BeginBapiTransaction(this RfcDestination destination)
	{
		ArgumentNullException.ThrowIfNull(destination);
		return new BapiTransaction(destination);
	}

	/// <summary>Gets the metadata of the parameter that holds the messages.</summary>
	/// <param name="function">The function.</param>
	/// <param name="returnParameter">The parameter name.</param>
	/// <returns>The metadata.</returns>
	/// <exception cref="ArgumentException">The function has no such parameter.</exception>
	internal static RfcParameterMetadata GetReturnParameter(IRfcFunction function, string returnParameter)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(returnParameter);

		int index = function.Metadata.TryNameToIndex(returnParameter);
		return index >= 0
			? function.Metadata[index]
			: throw new ArgumentException($"{function.Metadata.Name} has no parameter '{returnParameter}'.", nameof(returnParameter));
	}

	/// <summary>Adds the message of one <c>RETURN</c> structure, unless it is empty.</summary>
	/// <param name="messages">The list to add to.</param>
	/// <param name="row">The structure.</param>
	private static void AddMessage(List<BapiMessage> messages, IRfcStructure row)
	{
		BapiMessage message = new()
		{
			MessageType = GetField(row, "TYPE"),
			Id = GetField(row, "ID"),
			Number = row.Metadata.TryNameToIndex("NUMBER") >= 0 ? GetField(row, "NUMBER") : GetField(row, "CODE"),
			Message = GetField(row, "MESSAGE"),
		};

		// An untouched RETURN structure is the BAPI saying nothing.
		if (message.MessageType.Length > 0 || message.Message.Length > 0)
		{
			messages.Add(message);
		}
	}

	/// <summary>Gets a field that <c>BAPIRET2</c> and <c>BAPIRETURN</c> do not both have.</summary>
	/// <param name="row">The structure.</param>
	/// <param name="name">The field name.</param>
	/// <returns>The value, or an empty string when the structure has no such field.</returns>
	private static string GetField(IRfcStructure row, string name) =>
		row.Metadata.TryNameToIndex(name) >= 0 ? row.GetString(name) : string.Empty;
}
