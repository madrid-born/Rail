import escalatorIn from '../assets/escalator-in.svg';
import escalatorOut from '../assets/escalator-out.svg';
import stairs from '../assets/stairs.svg';
import elevator from '../assets/elevator.svg';

export const platformAccessIcons = [
  { key: 'escalatorIn', icon: escalatorIn, label: 'پله برقی به این سکو' },
  { key: 'escalatorOut', icon: escalatorOut, label: 'پله برقی از این سکو' },
  { key: 'stairs', icon: stairs, label: 'پله' },
  { key: 'elevator', icon: elevator, label: 'آسانسور' },
] as const;

export const entranceAccessIcons = [
  { key: 'escalatorDown', label: 'پله برقی از خیابان', icon: escalatorOut },
  { key: 'escalatorUp', label: 'پله برقی به خیابان', icon: escalatorIn },
  { key: 'stairs', label: 'پله', icon: stairs },
  { key: 'elavator', label: 'آسانسور', icon: elevator },
] as const;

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
