import {ArtistDto} from "../components/common/Dto";
import {API_URL} from "../config";
import {mantineErrorNotification} from "../components/common/mantineNotification";
import {authorizedHeaders} from "../hooks/authentication";

export async function getArtists(): Promise<ArtistDto[]> {
    const response = await fetch(`${API_URL}/artists`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch artists');
        throw new Error('Failed to fetch artists');
    }

    return response.json();
}

export async function getGenres(): Promise<string[]> {
    const response = await fetch(`${API_URL}/genres`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch artists');
        throw new Error('Failed to fetch artists');
    }

    return response.json();
}

export async function getSelectedArtists(accountId: string): Promise<string[]> {
    const response = await fetch(`${API_URL}/accounts/${accountId}/artists`, {headers: authorizedHeaders()});
    if (!response.ok) {
        mantineErrorNotification('Failed to fetch selected artists');
        return [];
    }
    return response.json();
}

export async function getUsersGenres(accountId: string): Promise<string[]> {
    const response = await fetch(`${API_URL}/accounts/${accountId}/genres`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch artists');
        throw new Error('Failed to fetch artists');
    }

    return response.json();
}

export async function getMusicianRoles(): Promise<string[]> {
    const response = await fetch(`${API_URL}/roles`, {
        method: 'GET',
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch musician roles');
        throw new Error('Failed to fetch musician roles');
    }

    return response.json();
}