import { parseMapPoint } from './journey';

const tripPath = '/trip/new';
const localTimestamp = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d{1,7})?)?(?:Z|[+-]\d{2}:\d{2})?$/i;

export function feedbackTripLink(query: Record<string, unknown>, execution?: {
  requestedTime?: string;
  asOf?: string;
  choice?: string;
}) {
  const source = { ...query };
  if (execution?.requestedTime) source.dateTime = execution.requestedTime;
  if (execution?.asOf) source.replayAsOf = execution.asOf;
  if (execution?.choice) source.choice = execution.choice;
  const { from, to } = source;
  if (typeof from !== 'string' || typeof to !== 'string' || !parseMapPoint(from) || !parseMapPoint(to)) return;
  const params = new URLSearchParams({ from, to });
  if (typeof source.dateTime === 'string' && localTimestamp.test(source.dateTime)) params.set('dateTime', source.dateTime);
  if (source.timeMode === 'arriveBy' || source.timeMode === 'departAt') params.set('timeMode', source.timeMode);
  for (const key of ['accessMode', 'exitMode']) {
    const mode = source[key];
    if (mode === 'walk' || mode === 'car' || mode === 'motorcycle') params.set(key, mode);
  }
  const stops = Array.isArray(source.viaStationIds) ? source.viaStationIds : [source.viaStationIds];
  for (const stop of [...new Set(stops)].slice(0, 8)) {
    if (typeof stop === 'string' && /^\d{1,10}$/.test(stop)) params.append('viaStationIds', stop);
  }
  if (typeof source.choice === 'string' && /^[a-z0-9:/-]{1,400}$/i.test(source.choice)) params.set('choice', source.choice);
  if (params.has('dateTime') && typeof source.replayAsOf === 'string' && localTimestamp.test(source.replayAsOf))
    params.set('replayAsOf', source.replayAsOf);
  return `${tripPath}?${params}`;
}

export function parseFeedbackTripLink(value: unknown) {
  if (typeof value !== 'string' || value.length > 1600 || !value.startsWith(`${tripPath}?`)) return;
  const params = new URLSearchParams(value.slice(tripPath.length + 1));
  return feedbackTripLink({ ...Object.fromEntries(params), viaStationIds: params.getAll('viaStationIds') });
}
