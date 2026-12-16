import {API_URL} from "../config";
import {authorizedHeaders, getUserId} from "../hooks/authentication";
import {mantineErrorNotification, mantineInformationNotification} from "../components/common/mantineNotification";

const SPOTIFY_REAUTH_NOTIFICATION =
    'Your Spotify connection has expired. Please link your Spotify account again.';

export async function requestSpotifyAccountLinkFromCode(spotifyConnectionPageUrl: string, code: string): Promise<void> {
    const response = await fetch(`${API_URL}/spotify/tokens`, {
        method: 'POST',
        headers: authorizedHeaders(),
        body: JSON.stringify({
            code: code,
            base_app_url: encodeURI(spotifyConnectionPageUrl)
        }),
    });

    if (response.status === 409) {
        mantineInformationNotification('Your account is already connected to a Spotify account');
        throw new Error(await response.text());
    } else if (!response.ok) {
        mantineErrorNotification('An error occurred while linking your Spotify account');
        throw new Error(await response.text());
    }
}

export async function fetchSpotifyTokens(): Promise<string | null> {
    const response = await fetch(`${API_URL}/spotify/tokens`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (response.ok) {
        return response.json();
    }
    if (response.status === 422) {
        return null;
    }

    mantineErrorNotification('Failed to verify Spotify account connection');
    throw new Error('Failed to verify Spotify account connection');
}

export async function fetchSpotifyAppClientId(): Promise<string> {
    const response = await fetch(`${API_URL}/spotify/app/clientId`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    const responseText = await response.text();

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch Spotify app client ID');
        throw new Error(responseText);
    }

    return responseText;
}

export interface TopArtist {
    id: string;
    name: string;
    imageUrl: string | null;
    genres?: string[];
}

export type SpotifyTimeRange = 'short_term' | 'medium_term' | 'long_term';

export interface TopTrack {
    id: string;
    name: string;
    imageUrl: string | null;
    artistNames: string[];
}

export type ListeningTab = 'artists' | 'songs' | 'followed';
export const listeningLimit = 20;

export async function getListeningItems(tab: ListeningTab, timeRange: SpotifyTimeRange) {
    const path = tab === 'followed'
        ? 'artists/spotify/followed'
        : `${tab === 'songs' ? 'tracks' : 'artists'}/spotify/top?timeRange=${timeRange}&limit=${listeningLimit}`;
    const response = await fetch(`${API_URL}/accounts/${getUserId()}/${path}`, {
        headers: authorizedHeaders(), cache: 'no-store'
    });
    if (response.status === 410) mantineInformationNotification(SPOTIFY_REAUTH_NOTIFICATION);
    if (response.status === 410 || response.status === 422) return null;
    if (!response.ok) throw new Error('Failed to load Spotify listening stats');
    return await response.json() as (TopArtist | TopTrack)[];
}
