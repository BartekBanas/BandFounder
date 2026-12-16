import {API_URL} from "../../../config";
import {mantineErrorNotification, mantineSuccessNotification} from "../../common/mantineNotification";
import {authorizedHeaders} from "../../../hooks/authentication";
import {beginSpotifyAuthorization, completeSpotifyAuthorization, notifySpotifyDisconnected} from "../../../api/spotify";

export async function redirectToSpotifyAuthorizationPage() {
    try {
        const url = new URL(await beginSpotifyAuthorization());
        const redirect = new URL(url.searchParams.get('redirect_uri') ?? '');
        if (redirect.origin !== window.location.origin) throw new Error('Incorrect Spotify callback origin');
        window.location.assign(url.href);
    } catch {
        mantineErrorNotification('Could not start Spotify authorization. Check the configured app address.');
    }
}

export async function linkAccountWithSpotifyFromCode(): Promise<void> {
    const params = new URLSearchParams(window.location.search);
    const state = params.get('state');
    const code = params.has('error') ? null : params.get('code');
    window.history.replaceState(null, '', window.location.pathname);
    try {
        if (!state) throw new Error('Missing authorization state');
        await completeSpotifyAuthorization(state, code);
        if (code) mantineSuccessNotification('Spotify account linked');
    } catch {
        mantineErrorNotification('Spotify authorization failed or expired. Please try again.');
    }
}

export async function deleteSpotifyCredential(): Promise<boolean> {
    try {
        const response = await fetch(`${API_URL}/accounts/spotify`, {
            method: 'DELETE', headers: authorizedHeaders()
        });
        if (!response.ok) throw new Error('Disconnect failed');
        notifySpotifyDisconnected();
        mantineSuccessNotification('Spotify account successfully disconnected');
        return true;
    } catch {
        mantineErrorNotification('Failed to disconnect your Spotify account. Try again.');
        return false;
    }
}
