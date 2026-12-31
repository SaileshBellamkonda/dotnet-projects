// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Calendar;

// One segment of the schedule as a calendar shows it. SourceId is the shift or override it comes from, and Start is
// where the segment starts, so both together name it for as long as the data stays the same.
internal sealed record CalendarEvent(Guid SourceId, DateTime Start, DateTime End, string Summary);
