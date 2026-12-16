import {fireEvent, render, screen} from '@testing-library/react';
import {expect, it, vi} from 'vitest';
import {ListeningDrawer} from './ListeningDrawer';

vi.mock('../../api/spotify', () => ({
    listeningLimit: 20,
    onSpotifyDisconnected: () => () => {},
    getListeningItems: async (tab: string) => Array.from({length: 50}, (_, i) => ({
        id: String(i), name: `${tab} ${i}`, ...(tab === 'songs' ? {artistNames: ['Singer']} : {})
    })),
}));

it('limits and links each private Spotify list', async () => {
    render(<ListeningDrawer/>);
    fireEvent.click(screen.getByRole('button', {name: 'Listening stats'}));
    expect(screen.getByAltText('Spotify')).toBeInTheDocument();
    expect(screen.getByText('Past year')).toBeInTheDocument();
    for (const [label, tab] of [['Artists', 'artists'], ['Songs', 'songs'], ['Following', 'followed']]) {
        fireEvent.click(screen.getByRole('tab', {name: label}));
        const item = await screen.findByText(`${tab} 19`);
        expect(item.closest('a')).toHaveAttribute('href',
            `https://open.spotify.com/${tab === 'songs' ? 'track' : 'artist'}/19`);
        expect(screen.getAllByRole('listitem')).toHaveLength(20);
        expect(screen.getByText('Explore on Spotify')).toHaveAttribute('href', 'https://open.spotify.com/');
    }
});
