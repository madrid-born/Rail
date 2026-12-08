export interface PlatformContribution {
  id: number;
  routeId?: number;
  lineId: number;
  lineNameFa: string;
  lineColor: string;
  directionNameFa: string;
  originNameFa: string;
  towardHigherSequence: boolean;
  isArrival?: boolean;
  carriageCount: number;
  doorsPerCarriage: number | null;
}

export async function isStationClosedForContributions(response: Response) {
  if (response.status !== 404) return false;
  const error = await response.json().catch(() => undefined);
  return error?.code === 'station_not_open_for_contributions';
}
