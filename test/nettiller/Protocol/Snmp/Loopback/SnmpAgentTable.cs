// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// The variables of a version 1 or 2c agent, and its answers to Get, GetNext, GetBulk and Set. Requests are read and answers built with <see cref="MiniBer"/> only.
/// </summary>
/// <remarks>
/// Give <see cref="Answer"/> to a <see cref="LoopbackSnmpAgent"/> as its responder. A datagram with another community, or one that is no request of these versions, gets no answer, which is what an agent does
/// (RFC 1157 section 4.1).
/// </remarks>
/// <param name="community">The community the agent knows.</param>
internal sealed class SnmpAgentTable(string community = "public")
{
	private const int GET = 0xA0;

	private const int GET_NEXT = 0xA1;

	private const int RESPONSE = 0xA2;

	private const int SET = 0xA3;

	private const int GET_BULK = 0xA5;

	// Error statuses of RFC 3416 section 3.
	private const int TOO_BIG = 1;

	private const int NO_SUCH_NAME = 2;

	private const int NOT_WRITABLE = 17;

	private static readonly Comparer<uint[]> _order = Comparer<uint[]>.Create(static (left, right) => left.AsSpan().SequenceCompareTo(right));

	private readonly Lock _state = new();

	private readonly byte[] _community = System.Text.Encoding.UTF8.GetBytes(community);

	private readonly SortedDictionary<uint[], Variable> _variables = new(_order);

	private readonly Dictionary<string, int> _errors = new(StringComparer.Ordinal);

	private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

	/// <summary>Gets or sets the largest response the agent sends.</summary>
	public int MaxResponseSize { get; set; } = 65_507;

	/// <summary>Adds or replaces a variable.</summary>
	/// <param name="oid">The identifier.</param>
	/// <param name="value">The encoded value.</param>
	/// <param name="writable">Whether a Set may change it.</param>
	public void Add(string oid, byte[] value, bool writable = true)
	{
		lock (_state)
		{
			_variables[Arcs(oid)] = new Variable(value, writable);
		}
	}

	/// <summary>Answers a request that names the identifier with an error status.</summary>
	/// <param name="oid">The identifier.</param>
	/// <param name="status">The error status.</param>
	public void FailWith(string oid, int status)
	{
		lock (_state)
		{
			_errors[oid] = status;
		}
	}

	/// <summary>Answers a Get of the identifier as an object without that instance.</summary>
	/// <param name="oid">The identifier.</param>
	public void NoSuchInstance(string oid)
	{
		lock (_state)
		{
			_ = _missing.Add(oid);
		}
	}

	/// <summary>Builds the answer to a datagram.</summary>
	/// <param name="datagram">The datagram.</param>
	/// <returns>The response, or <see langword="null"/> for no answer.</returns>
	public byte[]? Answer(ReadOnlyMemory<byte> datagram)
	{
		try
		{
			lock (_state)
			{
				return Respond(datagram.Span);
			}
		}
		catch (Exception exception) when (exception is FormatException or ArgumentException or IndexOutOfRangeException)
		{
			return null;
		}
	}

	/// <summary>Answers the PDU of a version 3 request, whose security the caller has already checked, as a version 2c request is answered.</summary>
	/// <param name="pdu">The encoded request PDU.</param>
	/// <returns>The encoded response PDU, or <see langword="null"/> for no answer.</returns>
	public byte[]? AnswerPdu(byte[] pdu)
	{
		byte[]? response = Answer(MiniBer.Sequence(MiniBer.Integer(1), MiniBer.OctetString(_community), pdu));
		if (response is null)
		{
			return null;
		}

		MiniBer.Element answer = MiniBer.Read(MiniBer.Read(response)[0].Content)[2];
		return MiniBer.Tlv(answer.Tag, answer.Content);
	}

	private static uint[] Arcs(string oid) => [.. oid.Split('.').Select(static arc => uint.Parse(arc, CultureInfo.InvariantCulture))];

	private static byte[] Binding(string oid, byte[] value) => MiniBer.Sequence(MiniBer.Oid(oid), value);

	private byte[]? Respond(ReadOnlySpan<byte> datagram)
	{
		List<MiniBer.Element> message = MiniBer.Read(MiniBer.Read(datagram)[0].Content);
		long version = MiniBer.ToInteger(message[0].Content);
		if (version is not (0 or 1) || !message[1].Content.AsSpan().SequenceEqual(_community))
		{
			return null;
		}

		int type = message[2].Tag;
		List<MiniBer.Element> pdu = MiniBer.Read(message[2].Content);
		List<(string Oid, byte[] Value)> request = [.. MiniBer.Read(pdu[3].Content).Select(static binding =>
		{
			List<MiniBer.Element> parts = MiniBer.Read(binding.Content);
			return (MiniBer.ToOid(parts[0].Content), MiniBer.Tlv(parts[1].Tag, parts[1].Content));
		})];
		byte[] requestId = MiniBer.Tlv(pdu[0].Tag, pdu[0].Content);

		byte[] Response(int status, int index, IEnumerable<(string Oid, byte[] Value)> bindings) => MiniBer.Sequence(
			MiniBer.Integer(version),
			MiniBer.OctetString(_community),
			MiniBer.Constructed(RESPONSE, requestId, MiniBer.Integer(status), MiniBer.Integer(index), MiniBer.Sequence([.. bindings.Select(static binding => Binding(binding.Oid, binding.Value))])));

		for (int i = 0; i < request.Count; i++)
		{
			if (_errors.TryGetValue(request[i].Oid, out int status))
			{
				return Response(status, i + 1, request);
			}
		}

		bool first = version == 0;
		List<(string Oid, byte[] Value)> answers = [];
		switch (type)
		{
			case GET:
				foreach ((string oid, _) in request)
				{
					if (_variables.TryGetValue(Arcs(oid), out Variable? variable))
					{
						answers.Add((oid, variable.Value));
					}
					else if (first)
					{
						return Response(NO_SUCH_NAME, answers.Count + 1, request);
					}
					else
					{
						answers.Add((oid, MiniBer.Null(_missing.Contains(oid) ? (byte)0x81 : (byte)0x80)));
					}
				}

				break;

			case GET_NEXT:
				foreach ((string oid, _) in request)
				{
					(string Oid, byte[] Value)? next = Next(oid);
					if (next is null && first)
					{
						return Response(NO_SUCH_NAME, answers.Count + 1, request);
					}

					answers.Add(next ?? (oid, MiniBer.Null(0x82)));
				}

				break;

			case GET_BULK when !first:
				answers = Bulk(request, (int)MiniBer.ToInteger(pdu[1].Content), (int)MiniBer.ToInteger(pdu[2].Content));

				// A GetBulk that does not fit is cut from the end (RFC 3416 section 4.2.3).
				while (answers.Count > 0 && Response(0, 0, answers).Length > MaxResponseSize)
				{
					answers.RemoveAt(answers.Count - 1);
				}

				break;

			case SET:
				for (int i = 0; i < request.Count; i++)
				{
					if (!_variables.TryGetValue(Arcs(request[i].Oid), out Variable? variable) || !variable.Writable)
					{
						return Response(first ? NO_SUCH_NAME : NOT_WRITABLE, i + 1, request);
					}
				}

				// All or nothing: every binding was checked before the first is stored.
				foreach ((string oid, byte[] value) in request)
				{
					_variables[Arcs(oid)] = new Variable(value, Writable: true);
				}

				answers = request;
				break;

			default:
				return null;
		}

		byte[] response = Response(0, 0, answers);

		// RFC 1157 section 4.1.2 echoes the request in a tooBig; RFC 3416 section 4.2.1 sends no bindings.
		return response.Length <= MaxResponseSize ? response : Response(TOO_BIG, 0, first ? request : []);
	}

	private (string Oid, byte[] Value)? Next(string oid)
	{
		uint[] arcs = Arcs(oid);
		foreach (KeyValuePair<uint[], Variable> entry in _variables)
		{
			if (_order.Compare(entry.Key, arcs) > 0)
			{
				return (string.Join('.', entry.Key), entry.Value.Value);
			}
		}

		return null;
	}

	// RFC 3416 section 4.2.3: one successor for each non-repeater, then rounds over the others.
	private List<(string Oid, byte[] Value)> Bulk(List<(string Oid, byte[] Value)> request, int nonRepeaters, int maxRepetitions)
	{
		int single = Math.Min(nonRepeaters, request.Count);
		List<(string Oid, byte[] Value)> answers = [.. request.Take(single).Select(binding => Next(binding.Oid) ?? (binding.Oid, MiniBer.Null(0x82)))];
		List<string> names = [.. request.Skip(single).Select(static binding => binding.Oid)];
		for (int round = 0; round < maxRepetitions && names.Count > 0; round++)
		{
			bool more = false;
			for (int i = 0; i < names.Count; i++)
			{
				(string Oid, byte[] Value)? next = Next(names[i]);
				more |= next is not null;
				answers.Add(next ?? (names[i], MiniBer.Null(0x82)));
				names[i] = next?.Oid ?? names[i];
			}

			if (!more)
			{
				break;
			}
		}

		return answers;
	}

	private sealed record Variable(byte[] Value, bool Writable);
}
