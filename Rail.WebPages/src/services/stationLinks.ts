import type { Router } from 'vue-router';
import { bridge } from './auth';

export function stationShareUrl(stationId: string, lineId?: number) {
  const url = new URL(`https://railapi.kofi.rest/open/stations/${encodeURIComponent(stationId)}`);
  if (lineId !== undefined) url.searchParams.set('lineId', String(lineId));
  return url.href;
}

export function listenForSharedStations(router: Router) {
  let listening = true;
  async function openPendingStation() {
    try {
      const native = await bridge();
      if (!native || !listening) return;
      const path = await native.InvokeDotNet('TakePendingStationLink');
      if (listening && typeof path === 'string') await router.push(path);
    } catch (error) {
      console.warn('Rail could not open the shared station.', error);
    }
  }
  window.addEventListener('rail:station-link', openPendingStation);
  void openPendingStation();
  return () => {
    listening = false;
    window.removeEventListener('rail:station-link', openPendingStation);
  };
}
