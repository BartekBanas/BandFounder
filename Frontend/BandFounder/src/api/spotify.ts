import {API_URL} from "../config";
import {authorizedHeaders, getUserId} from "../hooks/authentication";
import {mantineInformationNotification} from "../components/common/mantineNotification";

export const spotifyDisconnected = 'bandfounder:spotify-disconnected';

export function notifySpotifyDisconnected() {
    window.dispatchEvent(new Event(spotifyDisconnected));
    if (typeof BroadcastChannel !== 'undefined') {
        const channel = new BroadcastChannel(spotifyDisconnected);
        channel.postMessage('disconnected');
        channel.close();
    }
}

export function onSpotifyDisconnected(listener: () => void) {
    window.addEventListener(spotifyDisconnected, listener);
    const channel = typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel(spotifyDisconnected) : null;
    channel?.addEventListener('message', listener);
    return () => {
        channel?.close();
        window.removeEventListener(spotifyDisconnected, listener);
    };
}

const SPOTIFY_REAUTH_NOTIFICATION =
    'Your Spotify connection has expired. Please link your Spotify account again.';

export async function beginSpotifyAuthorization(): Promise<string> {
    const response = await fetch(`${API_URL}/spotify/authorization`, {
        method: 'POST', headers: authorizedHeaders()
    });
    if (!response.ok) throw new Error('Failed to start Spotify authorization');
    return (await response.json()).url;
}

export async function completeSpotifyAuthorization(state: string, code: string | null): Promise<void> {
    const response = await fetch(`${API_URL}/spotify/tokens`, {
        method: 'POST', headers: authorizedHeaders(), body: JSON.stringify({state, code})
    });
    if (!response.ok) throw new Error('Invalid or expired Spotify authorization');
}

export async function isSpotifyConnected(): Promise<boolean> {
    const response = await fetch(`${API_URL}/spotify/connected`, {
        headers: authorizedHeaders(), cache: 'no-store'
    });
    if (!response.ok) throw new Error('Failed to verify Spotify account connection');
    return response.json();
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
    if (response.status === 410 || response.status === 422) {
        notifySpotifyDisconnected();
        return null;
    }
    if (!response.ok) throw new Error('Failed to load Spotify listening stats');
    return await response.json() as (TopArtist | TopTrack)[];
}
