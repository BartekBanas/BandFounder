import {useEffect, useState} from "react";
import UseSpotifyConnected from "../../../hooks/useSpotifyAccountLinked";
import {useNavigate} from "react-router-dom";
import {deleteSpotifyCredential, redirectToSpotifyAuthorizationPage} from "./spotifyConnection";
import {sleep} from "../../common/utils";
import {muiDarkTheme} from "../../../styles/muiDarkTheme";
import {SpotifyIcon} from "./SpotifyIcon";
import {Button, Dialog, DialogActions, DialogContent, DialogTitle, Link} from "@mui/material";

export function SpotifyConnectionButton() {
    const [showConsent, setShowConsent] = useState(false);
    const [isConnectedToSpotify, setIsConnectedToSpotify] = useState<boolean>(false);
    const [loading, setLoading] = useState<boolean>(true);
    const [refresh, setRefresh] = useState<boolean>(false);
    const navigate = useNavigate();

    useEffect(() => {
        const checkSpotifyConnection = async () => {
            const isConnected = await UseSpotifyConnected();
            setIsConnectedToSpotify(isConnected);
            setLoading(false);
        };

        checkSpotifyConnection();
    }, [navigate, refresh]);

    const handleDelete = async () => {
        await deleteSpotifyCredential();
        await sleep(100);

        setRefresh(!refresh);
    };

    return (
        <>
            {isConnectedToSpotify ? (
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
                    onClick={handleDelete}
                >
                    Disconnect with Spotify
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
                    disabled={loading}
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