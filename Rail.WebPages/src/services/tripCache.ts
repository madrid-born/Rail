import type { WalkingJourneyResult } from './journey';

interface CachedTrip {
  response: WalkingJourneyResult;
  selectedChoiceId?: string;
}
const trips = new Map<string, CachedTrip>();

export function cachedTrip(key: string): CachedTrip | undefined {
  const entry = trips.get(key);
  if (entry) { trips.delete(key); trips.set(key, entry); }
  return entry;
}
export function forgetTrip(key: string) {
  trips.delete(key);
}
export function cacheTrip(key: string, response: WalkingJourneyResult, selectedChoiceId?: string) {
  trips.delete(key);
  if (trips.size >= 8) trips.delete(trips.keys().next().value!);
  trips.set(key, { response, selectedChoiceId });
}
export function rememberTripChoice(key: string, id: string | undefined) {
  const entry = trips.get(key);
  if (entry) entry.selectedChoiceId = id;
}
