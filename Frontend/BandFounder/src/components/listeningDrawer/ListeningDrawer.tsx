import React, {FC, useEffect, useState} from 'react';
import {useDisclosure} from '@mantine/hooks';
import {
    CircularProgress,
    Drawer,
    IconButton,
    Tab,
    Tabs,
    ToggleButton,
    ToggleButtonGroup,
} from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import HeadphonesIcon from '@mui/icons-material/Headphones';
import {onSpotifyDisconnected, getListeningItems, listeningLimit, ListeningTab, SpotifyTimeRange, TopArtist, TopTrack} from '../../api/spotify';
import spotifyLogo from './spotify-white.svg';
import '../../styles/customScrollbar.css';
import './ListeningDrawer.css';

const PERIOD_OPTIONS: { value: SpotifyTimeRange; label: string }[] = [
    {value: 'short_term', label: '1 month'},
    {value: 'medium_term', label: '6 months'},
    {value: 'long_term', label: 'Past year'},
];

export const ListeningDrawer: FC = () => {
    const [opened, {open, close}] = useDisclosure(false);
    const [timeRange, setTimeRange] = useState<SpotifyTimeRange>('medium_term');
    const [tab, setTab] = useState<ListeningTab>('artists');
    const [items, setItems] = useState<(TopArtist | TopTrack)[]>([]);
    const [status, setStatus] = useState<'loading' | 'ready' | 'unlinked' | 'error'>('loading');

    useEffect(() => {
        if (!opened) {
            setItems([]);
            return;
        }

        let cancelled = false;
        const unsubscribe = onSpotifyDisconnected(() => {
            cancelled = true;
            setItems([]);
            setStatus('unlinked');
        });
        setStatus('loading');
        getListeningItems(tab, timeRange).then(result => {
            if (cancelled) return;
            setItems(result?.slice(0, listeningLimit) ?? []);
            setStatus(result ? 'ready' : 'unlinked');
        }).catch(() => {
            if (!cancelled) setStatus('error');
        });

        return () => {
            cancelled = true;
            unsubscribe();
        };
    }, [opened, timeRange, tab]);

    const handlePeriodChange = (
        _event: React.MouseEvent<HTMLElement>,
        value: SpotifyTimeRange | null
    ) => {
        if (value) {
            setTimeRange(value);
        }
    };

    return (
        <>
            <IconButton color="inherit" onClick={open} aria-label="Listening stats">
                <HeadphonesIcon/>
            </IconButton>

            <Drawer
                className="listening-drawer"
                open={opened}
                onClose={close}
                anchor="right"
            >
                <header className="listening-drawer__header">
                    <h1 className="listening-drawer__title">Listening stats</h1>
                    <img width="92" src={spotifyLogo} alt="Spotify"/>
                    <IconButton
                        className="listening-drawer__close"
                        onClick={close}
                        aria-label="Close listening stats"
                        size="small"
                    >
                        <CloseIcon/>
                    </IconButton>
                </header>

                <div className="listening-drawer__controls">
                    <ToggleButtonGroup
                        className="listening-drawer__periods"
                        disabled={tab === "followed"}
                        exclusive
                        size="small"
                        value={timeRange}
                        onChange={handlePeriodChange}
                        aria-label="Time period"
                    >
                        {PERIOD_OPTIONS.map((option) => (
                            <ToggleButton key={option.value} value={option.value}>
                                {option.label}
                            </ToggleButton>
                        ))}
                    </ToggleButtonGroup>

                    <Tabs
                        className="listening-drawer__tabs"
                        value={tab}
                        onChange={(_event, value: ListeningTab) => setTab(value)}
                        variant="fullWidth"
                    >
                        <Tab label="Artists" value="artists"/>
                        <Tab label="Songs" value="songs"/>
                        <Tab label="Following" value="followed"/>
                    </Tabs>
                </div>

                <div className="listening-drawer__body custom-scrollbar">
                    {status === 'loading' ? (
                        <div className="listening-drawer__status">
                            <CircularProgress size={28}/>
                        </div>
                    ) : status === 'error' ? (
                        <p className="listening-drawer__status-text">Couldn?t load Spotify. Close and reopen to retry.</p>
                    ) : status === 'unlinked' ? (
                        <p className="listening-drawer__status-text">
                            Connect your Spotify account to see listening stats.
                        </p>
                    ) : (
                        <>
                            <ol className="listening-drawer__list">
                                {items.map((item, index) => {
                                    const track = 'artistNames' in item;
                                    const details = track ? item.artistNames : item.genres;
                                    return (
                                        <li key={item.id}>
                                            <a className="listening-drawer__row" target="_blank" rel="noopener noreferrer"
                                               href={`https://open.spotify.com/${track ? 'track' : 'artist'}/${item.id}`}>
                                                <span className="listening-drawer__rank">{index + 1}</span>
                                                {item.imageUrl && (
                                                    <img className="listening-drawer__avatar" src={item.imageUrl}
                                                         alt="" loading="lazy" referrerPolicy="no-referrer"/>
                                                )}
                                                <span className="listening-drawer__meta">
                                                    <span className="listening-drawer__name">{item.name}</span>
                                                    <span className="listening-drawer__secondary">{details?.join(', ')}</span>
                                                </span>
                                            </a>
                                        </li>
                                    );
                                })}
                            </ol>
                            {!items.length && <p className="listening-drawer__status-text">No results yet.</p>}
                            <a className="listening-drawer__explore" target="_blank" rel="noopener noreferrer"
                               href="https://open.spotify.com/">Explore on Spotify</a>
                        </>
                    )}
                </div>
            </Drawer>
        </>
    );
};
