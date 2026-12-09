import type { MetroRoute, RouteStop, Station } from './network';
import { apiBase } from './api';

export interface StationDetails extends Station {
  latitude: number;
  longitude: number;
  amenities: { type: number; isAvailable: boolean | null }[];
  entrances: { code: string; latitude: number | null; longitude: number | null;
    escalatorUp: boolean | null; escalatorDown: boolean | null; elavator?: boolean; stairs?: boolean }[];
}

const preferences = new Map<string, number>();
const preferenceKey = (stationId: string) => `rail.station.line.v1:${encodeURIComponent(stationId)}`;

export function rememberedStationLine(stationId: string): number | undefined {
  let saved = preferences.get(stationId);
  try {
    const raw = localStorage.getItem(preferenceKey(stationId));
    if (raw !== null && saved === undefined) saved = Number(raw);
  } catch { /* Session preferences still work when storage is unavailable. */ }
  return saved !== undefined && Number.isInteger(saved) && saved > 0 && saved <= 255 ? saved : undefined;
}

export function preferredStationLine(stationId: string, lineIds: number[]): number | undefined {
  const saved = rememberedStationLine(stationId);
  return saved !== undefined && lineIds.includes(saved) ? saved : [...lineIds].sort((a, b) => a - b)[0];
}

export function saveStationLine(stationId: string, lineId: number) {
  preferences.set(stationId, lineId);
  try { localStorage.setItem(preferenceKey(stationId), String(lineId)); } catch { /* Use the session copy. */ }
}

export function stationWindow(route: MetroRoute, stationId: string, include?: (stop: RouteStop) => boolean) {
  const stops = [...route.stops].sort((a, b) => a.sequence - b.sequence);
  const selected = stops.find(stop => stop.stationId === stationId);
  if (!selected) return { start: 0, stops: [] };
  const visible = include ? stops.filter(include) : stops;
  const index = visible.findIndex(stop => stop.sequence >= selected.sequence);
  const anchor = index >= 0 ? index : visible.length - 1;
  const start = Math.max(0, Math.min(anchor - 2, visible.length - 5));
  return { start, stops: visible.slice(start, start + 5) };
}

export function stationNeighborhoodWindow(route: MetroRoute, stationId: string, stations: ReadonlyMap<string, Station>, showUnbuilt: boolean) {
  return stationWindow(route, stationId, stop => {
    if (showUnbuilt) return true;
    const station = stations.get(stop.stationId);
    return stop.status === 'operational' && (!station || (station.infrastructureStatus === 'operational'
      && station.lines.some(line => line.lineId === route.lineId && line.isOperational)));
  });
}

export function stationWindowPosition(routePosition: number, visibleIndices: readonly number[]) {
  const end = visibleIndices.findIndex(index => index >= routePosition);
  if (end < 0) return;
  if (visibleIndices[end] === routePosition) return end;
  if (end === 0) return;
  const start = visibleIndices[end - 1]!;
  return end - 1 + (routePosition - start) / (visibleIndices[end]! - start);
}

export async function fetchStationDetails(stationId: string, signal: AbortSignal): Promise<StationDetails> {
  const response = await fetch(`${apiBase}/api/stations/${encodeURIComponent(stationId)}`, {
    signal, headers: { Accept: 'application/json' },
  });
  if (!response.ok) throw new Error(`Station details HTTP ${response.status}`);
  return response.json();
}
