import type { MetroRoute } from './network';
import type { BoardTrip } from './stationBoard';

interface Pattern {
  scheduleGroupId: number;
  dayTypeId: number;
  directionStationId: string;
  isExpress: boolean;
  stops: { sequence: number; stationId: string }[];
  legs: { fromSequence: number; travelSeconds: number; extraBeforeLocal: number; extraBeforeExpress: number }[];
}

interface Departure {
  id: number;
  scheduleGroupId: number;
  dayTypeId: number;
  serviceDate: string;
  departureAt: string;
  nextIsExpress: boolean | null;
}

export interface RouteDailySchedule { date: string; patterns: Pattern[]; trips: Departure[] }

type StopOffset = Pattern['stops'][number] & { arrival: number; departure: number | null };
export interface DailyTrain {
  trip: Departure;
  pattern: Pattern;
  forward: boolean;
  departure: number;
  arrival: number | undefined;
  offsets: StopOffset[] | undefined;
}

const tehranDay = new Intl.DateTimeFormat('sv-SE', {
  timeZone: 'Asia/Tehran', year: 'numeric', month: '2-digit', day: '2-digit',
});
export const tehranDate = (at: number | string) => tehranDay.format(new Date(at));

function stopOffsets(pattern: Pattern, nextIsExpress: boolean | null): StopOffset[] | undefined {
  const legs = new Map(pattern.legs.map(leg => [leg.fromSequence, leg]));
  if (pattern.stops.length < 2 || legs.size !== pattern.stops.length - 1) return;
  // Match Metro.TimetableSeconds: 30-second dwell, including boarding before the origin departure.
  const dwell = 30;
  const offsets: StopOffset[] = [{ ...pattern.stops[0]!, arrival: -dwell, departure: 0 }];
  let departure = 0;
  for (let index = 1; index < pattern.stops.length; index++) {
    const leg = legs.get(pattern.stops[index - 1]!.sequence);
    if (!leg) return;
    const extra = nextIsExpress === null ? 0 : nextIsExpress ? leg.extraBeforeExpress : leg.extraBeforeLocal;
    const travel = leg.travelSeconds + extra;
    if (travel < 0) return;
    const arrival = departure + travel;
    departure = arrival + dwell;
    offsets.push({ ...pattern.stops[index]!, arrival, departure: index === pattern.stops.length - 1 ? null : departure });
  }
  return offsets;
}

export function dailyTrains(schedule: RouteDailySchedule, route: MetroRoute): DailyTrain[] {
  const indices = new Map(route.stops.map(stop => [stop.stationId, stop.sequence]));
  const key = (item: Departure | Pattern) => `${item.scheduleGroupId}:${item.dayTypeId}`;
  const patterns = new Map(schedule.patterns.map(pattern => [key(pattern), {
    pattern, offsetsByNext: new Map<boolean | null, StopOffset[] | undefined>(),
  }]));
  return schedule.trips.flatMap(trip => {
    const entry = patterns.get(key(trip));
    if (!entry) return [];
    const { pattern, offsetsByNext } = entry;
    if (!offsetsByNext.has(trip.nextIsExpress))
      offsetsByNext.set(trip.nextIsExpress, stopOffsets(pattern, trip.nextIsExpress));
    const offsets = offsetsByNext.get(trip.nextIsExpress);
    const departure = Date.parse(trip.departureAt);
    const terminal = offsets?.at(-1);
    const origin = indices.get(pattern.stops[0]!.stationId);
    const destination = indices.get(pattern.stops.at(-1)!.stationId) ?? indices.get(pattern.directionStationId);
    return [{ trip, pattern, forward: (destination ?? Infinity) >= (origin ?? -Infinity), departure,
      arrival: terminal && departure + terminal.arrival * 1000, offsets }];
  });
}

export function dailyTrainStatus(train: DailyTrain, now: number) {
  if (now < train.departure) return 'upcoming';
  if (train.arrival === undefined) return 'unknown';
  return now < train.arrival ? 'active' : 'finished';
}

export function dailyTrainJourney(train: DailyTrain, route: MetroRoute, now: number): BoardTrip {
  const time = (offset: number) => train.departure + offset * 1000;
  const iso = (offset: number) => new Date(time(offset)).toISOString();
  const offsets = train.offsets ?? [];
  let position: BoardTrip['position'] = null;
  const active = dailyTrainStatus(train, now) === 'active';
  for (const [index, stop] of active ? offsets.entries() : []) {
    if (now === time(stop.arrival) || (stop.departure !== null && now >= time(stop.arrival) && now < time(stop.departure))) {
      position = { station: stop.stationId, fromStation: null, toStation: null };
      break;
    }
    const next = offsets[index + 1];
    if (stop.departure !== null && next && now >= time(stop.departure) && now < time(next.arrival)) {
      position = { station: null, fromStation: stop.stationId, toStation: next.stationId };
      break;
    }
  }
  return { id: train.trip.id, serviceDate: train.trip.serviceDate, routeId: route.id, lineId: route.lineId,
    directionStationId: train.pattern.directionStationId, position,
    stops: offsets.map(stop => ({ sequence: stop.sequence, stationId: stop.stationId,
      arrivalAt: iso(stop.arrival), departureAt: stop.departure === null ? null : iso(stop.departure) })) };
}
