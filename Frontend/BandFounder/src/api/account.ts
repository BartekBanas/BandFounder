import {API_URL} from "../config";
import {
    authorizedHeader,
    authorizedHeaders,
    getAuthToken,
    getUserId
} from "../hooks/authentication";
import {
    mantineErrorNotification,
    mantineInformationNotification,
    mantineSuccessNotification
} from "../components/common/mantineNotification";
import type {Account, AccountSettings, PasswordResetInfo} from "../types/Account";
import {commonTaste} from "../types/CommonTaste";

export async function registerAccount(name: string, email: string, password: string, acceptedAgreementVersion: number) {
    const response = await fetch(`${API_URL}/accounts`, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify({
            name, email, password, acceptedAgreementVersion
        }),
    });

    const responseContent: string = await response.text();

    if (response.ok) {
        return responseContent; // Authentication JWT
    } else if (response.status === 400 || response.status === 409) { // Relevant messages from the server
        throw new Error(responseContent);
    } else {
        throw new Error(`An error occurred during registration`);
    }
}

export async function login(usernameOrEmail: string, password: string): Promise<string> {
    const response = await fetch(`${API_URL}/accounts/authenticate`, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify({
            usernameOrEmail: usernameOrEmail,
            password: password,
        }),
    });

    const responseContent = await response.text();

    if (!response.ok) {
        const error: any = new Error(responseContent || `HTTP ${response.status} ${response.statusText}`);
        error.status = response.status;
        error.responseText = responseContent;

        throw error;
    }

    return responseContent; // Authentication JWT
}

export async function requestPasswordReset(email: string): Promise<void> {
    const response = await fetch(`${API_URL}/accounts/password-reset/request`, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify({email}),
    });

    if (!response.ok) {
        throw new Error(await response.text() || 'Failed to request password reset');
    }
}

export async function getPasswordResetInfo(token: string): Promise<PasswordResetInfo> {
    const response = await fetch(`${API_URL}/accounts/password-reset/info?token=${encodeURIComponent(token)}`, {
        method: 'GET',
    });

    if (!response.ok) {
        throw new Error(await response.text() || 'This password reset link is invalid or has expired');
    }

    return await response.json() as PasswordResetInfo;
}

export async function getPublicProfilePicture(accountId: string): Promise<string | null> {
    const response = await fetch(`${API_URL}/accounts/${accountId}/profile-picture`, {
        method: 'GET',
    });

    if (!response.ok) {
        return null;
    }

    return URL.createObjectURL(await response.blob());
}

export async function confirmEmailVerification(token: string): Promise<void> {
    const response = await fetch(`${API_URL}/accounts/email-verification/confirm`, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify({token}),
    });

    if (!response.ok) {
        throw new Error(await response.text() || 'Failed to verify email');
    }
}

export interface EmailVerificationResendResult {
    resendAvailableAt: string | null;
}

export class EmailVerificationResendError extends Error {
    constructor(message: string, public readonly resendAvailableAt: string | null) {
        super(message);
        this.name = 'EmailVerificationResendError';
    }
}

export async function resendEmailVerification(): Promise<EmailVerificationResendResult> {
    const response = await fetch(`${API_URL}/accounts/email-verification/resend`, {
        method: 'POST',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        if (response.status === 429) {
            const result = await response.json().catch(() => null) as EmailVerificationResendResult | null;
            const retryAfter = response.headers.get('Retry-After');
            const retryAfterSeconds = retryAfter === null ? NaN : Number(retryAfter);
            const retryAt = Number.isFinite(retryAfterSeconds)
                ? Date.now() + retryAfterSeconds * 1000
                : Date.parse(retryAfter ?? '');
            const resendAvailableAt = result?.resendAvailableAt ??
                (Number.isFinite(retryAt) ? new Date(retryAt).toISOString() : null);
            throw new EmailVerificationResendError(
                'Please wait before requesting another verification email.',
                resendAvailableAt
            );
        }

        throw new Error(await response.text() || 'Failed to resend verification email');
    }

    return await response.json() as EmailVerificationResendResult;
}

export async function completePasswordReset(token: string, newPassword: string): Promise<void> {
    const response = await fetch(`${API_URL}/accounts/password-reset/complete`, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json'
        },
        body: JSON.stringify({
            token,
            newPassword,
        }),
    });

    if (!response.ok) {
        throw new Error(await response.text() || 'Failed to reset password');
    }
}

export async function getMyAccount(): Promise<AccountSettings> {
    const response = await fetch(`${API_URL}/accounts/me`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch account details');
        throw new Error('Failed to fetch account details');
    }

    const account: AccountSettings = await response.json();
    return account;
}

export async function getCommonTaste(userId: string): Promise<commonTaste> {
    const response = await fetch(`${API_URL}/accounts/${userId}/commonTaste`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch common taste');
        throw new Error('Failed to fetch common taste');
    }

    return response.json();
}

export async function getAccount(accountId: string): Promise<Account> {
    const response = await fetch(`${API_URL}/accounts/${accountId}`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        throw new Error('Failed to fetch user');
    }

    return await response.json();
}

export async function getAccounts(): Promise<Account[]> {
    const response = await fetch(`${API_URL}/accounts`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch accounts');
        throw new Error('Failed to fetch accounts');
    }

    const accounts: Account[] = await response.json();
    return accounts;
}

export async function updateMyAccount(
    name: string | null,
    password: string | null,
    email: string | null,
    emailOnNewMessage?: boolean,
    emailUnreadDelayMinutes?: number
): Promise<AccountSettings> {
    const requestBody: {
        name?: string;
        password?: string;
        email?: string;
        emailOnNewMessage?: boolean;
        emailUnreadDelayMinutes?: number;
    } = {};

    requestBody.name = name ?? undefined;
    requestBody.password = password ?? undefined;
    requestBody.email = email ?? undefined;
    requestBody.emailOnNewMessage = emailOnNewMessage;
    requestBody.emailUnreadDelayMinutes = emailUnreadDelayMinutes;

    const response = await fetch(`${API_URL}/accounts/me`, {
        method: 'PATCH',
        headers: authorizedHeaders(),
        body: JSON.stringify(requestBody),
    });

    if (!response.ok) {
        throw new Error(await response.text());
    }

    return response.json();
}

export async function deleteMyAccount(): Promise<void> {
    const response = await fetch(`${API_URL}/accounts/me`, {
        method: 'DELETE',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        throw new Error(await response.text());
    }
}

export async function getAccountMusicianRoles(accountId: string): Promise<string[]> {
    const response = await fetch(`${API_URL}/accounts/${accountId}/roles`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        mantineErrorNotification('Failed to fetch musician roles');
        throw new Error('Failed to fetch musician roles');
    }

    return response.json();
}

export async function getMyMusicianRoles(): Promise<string[]> {
    return getAccountMusicianRoles(getUserId());
}

export async function deleteMyMusicianRole(role: string): Promise<void> {
    const response = await fetch(`${API_URL}/accounts/roles`, {
        method: 'DELETE',
        headers: authorizedHeaders(),
        body: JSON.stringify(role)
    });

    if (!response.ok) {
        mantineErrorNotification(`Failed to delete role ${role}`);
        throw new Error(`Failed to delete role ${role}`);
    }
}

export async function addMyMusicianRole(role: string): Promise<void> {
    try {
        const response = await fetch(`${API_URL}/accounts/roles`, {
            method: 'PUT',
            headers: {
                'Content-Type': 'application/json',
                'Authorization': `Bearer ${getAuthToken()}`,
            },
            body: JSON.stringify(role), // Ensure the role field is correctly formatted
        });

        if (!response.ok) {
            throw new Error(`Failed to add ${role} role to your account`);
        }

        if (response.status === 204) {
            mantineInformationNotification(`Your account already has role ${role} assigned`);
        } else {
            mantineSuccessNotification(`Role ${role} was added to your account`);
        }

    } catch (error) {
        mantineErrorNotification(`Failed to add ${role} role to your account`);
    }
}

export async function getUser(guid: string): Promise<Account> {
    try {
        const response = await fetch(`${API_URL}/accounts/${guid}`, {
            method: 'GET',
            headers: authorizedHeaders()
        });

        if (!response.ok) {
            if (response.status === 404) {
                mantineErrorNotification('User not found');
                throw new Error('User not found');
            } else if (response.status === 401) {
                mantineErrorNotification('Unauthorized (401)');
                throw new Error('Unauthorized');
            } else {
                mantineErrorNotification(`Failed to fetch user: ${response.status}`);
                throw new Error(`Failed to fetch user: ${response.status}`);
            }
        }

        const data: Account = await response.json();
        return data;
    } catch (error) {
        console.error(error);
        throw error;
    }
}

export async function getAccountByUsername(username: string): Promise<Account> {
    const response = await fetch(`${API_URL}/accounts?username=${encodeURIComponent(username)}`, {
        method: 'GET',
        headers: authorizedHeaders()
    });

    if (!response.ok) {
        const error = new Error(await response.text());
        Object.assign(error, {status: response.status});
        throw error;
    }

    return await response.json() as Account;
}

export async function getTopGenres(guid: string, genresToReturn: number = 10): Promise<string[]> {
    try {
        const response = await fetch(`${API_URL}/accounts/${guid}/genres`, {
            method: 'GET',
            headers: authorizedHeaders()
        });

        if (!response.ok) {
            throw new Error(await response.text());
        }

        const genres: string[] = await response.json();
        return genres.slice(0, genresToReturn);
    } catch (error) {
        console.error('Error getting top genres:', error);
        return [];
    }
}

const avatarCache = new Map<string, Promise<string | null>>();
const avatarChanges = new EventTarget();

export function subscribeToProfilePicture(accountId: string, onChange: () => void): () => void {
    avatarChanges.addEventListener(accountId, onChange);
    return () => avatarChanges.removeEventListener(accountId, onChange);
}

export function invalidateProfilePicture(accountId: string): void {
    // Drop the cache entry so the next fetch gets a fresh image.
    // Do not revoke the blob URL: other mounted avatars may still reference it.
    avatarCache.delete(accountId);
    avatarChanges.dispatchEvent(new Event(accountId));
}

export async function uploadProfilePicture(file: File): Promise<void> {
    const formData = new FormData();
    formData.append("file", file);

    const accountId = getUserId();
    const response = await fetch(`${API_URL}/accounts/${accountId}/profile-picture`, {
        method: 'PUT',
        headers: authorizedHeader(),
        body: formData,
    });

    if (!response.ok) {
        throw new Error(await response.text());
    }

    invalidateProfilePicture(accountId);
}

export function getProfilePicture(accountId: string): Promise<string | null> {
    const cached = avatarCache.get(accountId);
    if (cached) {
        return cached;
    }

    const promise = (async (): Promise<string | null> => {
        const response = await fetch(`${API_URL}/accounts/${accountId}/profile-picture`, {
            method: 'GET',
            headers: authorizedHeaders(),
        });

        if (!response.ok) {
            if (response.status === 404) {
                return null;
            }

            avatarCache.delete(accountId);
            mantineErrorNotification('Failed to fetch profile picture');
            throw new Error('Failed to fetch profile picture');
        }

        const blob = await response.blob();
        return URL.createObjectURL(blob);
    })();

    avatarCache.set(accountId, promise);
    return promise;
}
