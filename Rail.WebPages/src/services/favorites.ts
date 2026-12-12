import { authenticatedFetch } from './auth';

export enum FavoriteType {
  Station = 1,
  Navigation = 2,
}

type StationFavorite = { favoriteType: FavoriteType.Station; itemId: number };
type NavigationFavorite = { favoriteType: FavoriteType.Navigation; detailedJson: string };
export type FavoriteTarget = StationFavorite | NavigationFavorite;

export interface Favorite {
  id: number;
  favoriteType: FavoriteType;
  itemId: number | null;
  detailedJson: string | null;
  title: string | null;
  dateOfCreation: string | null;
  stationNameFa: string | null;
  stationNameEn: string | null;
}

const endpoint = '/api/favorites';

export async function listFavorites(signal?: AbortSignal): Promise<Favorite[]> {
  const response = await authenticatedFetch(endpoint, { signal });
  if (!response.ok) throw new Error('Could not load favorites');
  return response.json();
}

export async function saveFavorite(target: StationFavorite | (NavigationFavorite & { title: string })) {
  const response = await authenticatedFetch(endpoint, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(target),
  });
  if (!response.ok) throw new Error('Could not save favorite');
}

export async function removeFavorite(id: number) {
  const response = await authenticatedFetch(`${endpoint}/${id}`, { method: 'DELETE' });
  if (!response.ok) throw new Error('Could not remove favorite');
}
