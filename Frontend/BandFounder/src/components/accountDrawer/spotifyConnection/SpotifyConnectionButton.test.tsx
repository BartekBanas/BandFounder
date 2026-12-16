import {fireEvent, render, screen, waitFor} from '@testing-library/react';
import {afterEach, expect, it, vi} from 'vitest';
import {mantineErrorNotification, mantineSuccessNotification} from '../../common/mantineNotification';
import {SpotifyConnectionButton} from './SpotifyConnectionButton';

vi.mock('../../../hooks/authentication', () => ({authorizedHeaders: () => ({})}));
vi.mock('../../common/mantineNotification', () => ({
    mantineErrorNotification: vi.fn(), mantineSuccessNotification: vi.fn(), mantineInformationNotification: vi.fn(),
}));

afterEach(() => {
    vi.unstubAllGlobals();
    vi.clearAllMocks();
});

it('waits for confirmation and prevents duplicate disconnects', async () => {
    let finish!: (response: Response) => void;
    const request = vi.fn().mockResolvedValueOnce(Response.json(true))
        .mockReturnValueOnce(new Promise<Response>(resolve => { finish = resolve; }));
    vi.stubGlobal('fetch', request);
    render(<SpotifyConnectionButton/>);
    const button = await screen.findByText('Disconnect Spotify');
    fireEvent.click(button);
    fireEvent.click(button);
    expect(button).toBeDisabled();
    expect(request).toHaveBeenCalledTimes(2);
    expect(mantineSuccessNotification).not.toHaveBeenCalled();
    finish(new Response(null, {status: 204}));
    expect(await screen.findByText('Link Spotify Account')).toBeEnabled();
    expect(mantineSuccessNotification).toHaveBeenCalledOnce();
    expect(request).toHaveBeenCalledTimes(2);
});

it.each(['http', 'network'])('allows retry after %s failure', async failure => {
    const request = vi.fn().mockResolvedValueOnce(Response.json(true));
    if (failure === 'http') request.mockResolvedValueOnce(new Response(null, {status: 500}));
    else request.mockRejectedValueOnce(new Error('offline'));
    request.mockResolvedValueOnce(new Response(null, {status: 200}));
    vi.stubGlobal('fetch', request);
    render(<SpotifyConnectionButton/>);
    fireEvent.click(await screen.findByText('Disconnect Spotify'));
    await waitFor(() => expect(mantineErrorNotification).toHaveBeenCalledOnce());
    expect(mantineSuccessNotification).not.toHaveBeenCalled();
    fireEvent.click(await screen.findByText('Disconnect Spotify'));
    expect(await screen.findByText('Link Spotify Account')).toBeEnabled();
});

it('shows privacy details before starting authorization', async () => {
    const request = vi.fn().mockResolvedValueOnce(Response.json(false));
    vi.stubGlobal('fetch', request);
    render(<SpotifyConnectionButton/>);
    await waitFor(() => expect(screen.getByText('Link Spotify Account')).toBeEnabled());
    fireEvent.click(screen.getByText('Link Spotify Account'));
    expect(screen.getByRole('link', {name: 'privacy policy'})).toHaveAttribute('href', '/privacy');
    fireEvent.click(screen.getByText('Cancel'));
    expect(request).toHaveBeenCalledOnce();
});
