import {useEffect, useState} from "react";
import {isSpotifyConnected, onSpotifyDisconnected} from "../../../api/spotify";
import {deleteSpotifyCredential, redirectToSpotifyAuthorizationPage} from "./spotifyConnection";
import {muiDarkTheme} from "../../../styles/muiDarkTheme";
import {SpotifyIcon} from "./SpotifyIcon";
import {Button, Dialog, DialogActions, DialogContent, DialogTitle, Link} from "@mui/material";

export function SpotifyConnectionButton() {
    const [showConsent, setShowConsent] = useState(false);
    const [status, setStatus] = useState<'checking' | 'linked' | 'unlinked' | 'error'>('checking');
    const [pending, setPending] = useState(false);
    const [attempt, setAttempt] = useState(0);

    useEffect(() => {
        let cancelled = false;
        const unsubscribe = onSpotifyDisconnected(() => {
            cancelled = true;
            setStatus('unlinked');
        });
        setStatus('checking');
        isSpotifyConnected().then(connected => {
            if (!cancelled) setStatus(connected ? 'linked' : 'unlinked');
        }).catch(() => {
            if (!cancelled) setStatus('error');
        });
        return () => {
            cancelled = true;
            unsubscribe();
        };
    }, [attempt]);

    const handleDelete = async () => {
        if (pending) return;
        setPending(true);
        if (await deleteSpotifyCredential()) setStatus('unlinked');
        setPending(false);
    };

    if (status === 'error') {
        return <Button onClick={() => setAttempt(value => value + 1)}>Retry Spotify connection check</Button>;
    }

    return (
        <>
            {status === 'linked' ? (
                <Button
                    variant="contained"
                    sx={{
                        backgroundColor: muiDarkTheme.palette.error.main,
                        color: muiDarkTheme.palette.error.contrastText,
                        '&:hover': {
                            backgroundColor: muiDarkTheme.palette.error.dark,
                        },
                    }}
                    startIcon={<SpotifyIcon/>}
                    disabled={pending}
                    onClick={handleDelete}
                >
                    {pending ? 'Disconnecting?' : 'Disconnect Spotify'}
                </Button>
            ) : (
                <Button
                    variant="contained"
                    sx={{
                        backgroundColor: muiDarkTheme.palette.success.dark,
                        color: muiDarkTheme.palette.success.contrastText,
                        '&:hover': {
                            backgroundColor: muiDarkTheme.palette.success.dark,
                        },
                    }}
                    disabled={status === 'checking'}
                    onClick={() => setShowConsent(true)}
                    startIcon={<SpotifyIcon/>}
                >
                    Link Spotify Account
                </Button>
            )}
            <Dialog open={showConsent} onClose={() => setShowConsent(false)} aria-labelledby="spotify-consent">
                <DialogTitle id="spotify-consent">Connect Spotify for private listening stats?</DialogTitle>
                <DialogContent>
                    BandFounder requests your top artists, tracks and followed artists so only you can view
                    them in Listening stats. We store tokens on our server and check access while you?re away.
                    We never use these lists for matching or show them on your profile.
                    <p>Disconnect in Account under Spotify, or remove access in Spotify?s app settings.</p>
                    BandFounder is responsible for this use of your data. Read our{' '}
                    <Link color="inherit" href="/privacy" target="_blank" rel="noopener">privacy policy</Link>.
                </DialogContent>
                <DialogActions>
                    <Button onClick={() => setShowConsent(false)}>Cancel</Button>
                    <Button onClick={redirectToSpotifyAuthorizationPage}>Continue to Spotify</Button>
                </DialogActions>
            </Dialog>
        </>
    );
}