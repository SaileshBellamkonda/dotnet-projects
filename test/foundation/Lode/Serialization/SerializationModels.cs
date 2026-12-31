// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Numerics;

namespace GoldBull.Lode.Serialization;

internal sealed record Scalars(bool B, int I, long L, BigInteger Big, decimal M, double D, float F, string S);

internal sealed record Typed(byte[] Data, DateTimeOffset At, DateOnly Day, TimeOnly Opens, TimeSpan Span, Guid Id, IPAddress Host, Uri Home);

internal sealed record Holder<T>(T V);

internal sealed record Settings(string Name, int? Port, int Retries = 3);

internal sealed record Collections(int[] A, List<int> L, Dictionary<string, int> M);

internal sealed record Route(string Path);

internal sealed record Chars(char C, char? N, List<char> L, Dictionary<string, char> M);

internal sealed record Instants(DateTime A, DateTime? B);

internal sealed record Sets(HashSet<int> A, ISet<string> B, IReadOnlySet<int> C);

internal enum Color
{
	Red,
	DarkBlue,
}

[SuppressMessage("Design", "CA1069:Enums values should not be duplicated", Justification = "The alias is what the test is about.")]
internal enum Mode
{
	Off = 0,
	On = 1,
	Enabled = 1,
}

internal sealed record Paint(Color C, Color? N, List<Color> L, Dictionary<string, Color> M);

internal sealed record Router(List<Route> Routes);

internal abstract record Shape;

internal sealed record Circle(double R) : Shape;

internal sealed record Rect(double W, double H) : Shape;

internal sealed record Triangle(double A) : Shape;

internal sealed record Drawing(string Name, Shape Shape);

internal sealed record Pair(Shape First, Shape Second);

internal abstract record Command;

internal sealed record OrderId(string Value) : Command;

internal sealed record Off : Command;

internal sealed record Empty : Command;

internal abstract record NoDefault;

internal sealed record Only(int X) : NoDefault;

internal interface ILeft;

internal interface IRight;

internal sealed record Dual : ILeft, IRight;

internal abstract record Named;

internal sealed record Dotted(int X) : Named;

internal sealed record UnitSlots(Command Slot, Off Own);

internal sealed class Wrap
{
	public Wrap? Inner { get; set; }
}

internal sealed record Guarded
{
	public Guarded(int v)
		=> V = v > 0 ? v : throw new ArgumentOutOfRangeException(nameof(v));

	public int V { get; }
}
