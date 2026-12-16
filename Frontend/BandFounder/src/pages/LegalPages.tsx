import {Box, ThemeProvider} from "@mui/material";
import type {ReactNode} from "react";
import {muiDarkTheme} from "../styles/muiDarkTheme";

function LegalPage({children}: {children: ReactNode}) {
    return (
        <ThemeProvider theme={muiDarkTheme}>
            <Box component="main" sx={{bgcolor: "background.default", color: "text.primary", minHeight: "100vh",
                overflowY: "auto", height: "100dvh", "& a": {color: "inherit"}}}>
                <Box sx={{maxWidth: "68ch", mx: "auto", p: 3, lineHeight: 1.65}}>
                    <a href="/">BandFounder</a>
                    {children}
                </Box>
            </Box>
        </ThemeProvider>
    );
}

export function PrivacyPolicy() {
    const email = import.meta.env.VITE_PRIVACY_EMAIL?.trim();
    return (
        <LegalPage>
            <h1>Privacy policy</h1>
            <p>BandFounder is responsible for how we collect and use your data under this policy.
                For questions, corrections or deletion requests, contact {email
                    ? <a href={`mailto:${email}`}>{email}</a>
                    : <a href="https://github.com/BartekBanas">the project maintainer on GitHub</a>}.
                Keep account details out of public posts.</p>
            <h2>Your account and activity</h2>
            <p>We use your username, email, password hash and account settings to sign you in, protect your
                account and send verification, recovery and optional message emails. Our email provider
                processes the address and email contents. We use IP addresses to limit excessive requests.</p>
            <p>Other members can see your profile, picture, roles, favorite artists and listings.
                We use artists you choose to compare music preferences and rank listings.
                We store messages and read status to deliver conversations to participants and show unread activity.
                You can edit or delete your account in the account menu.</p>
            <h2>Optional Spotify connection</h2>
            <p>With your permission we store access and refresh tokens on our server and check that access
                remains valid, including while you are away. We request your top artists, tracks and followed
                artists from Spotify for your private listening view. We do not save these lists, share them with
                members or use them for matching.</p>
            <p>Choose Disconnect in the Spotify section of the account menu to delete the tokens.
                You can also <a href="https://www.spotify.com/account/apps/">remove access at Spotify</a>.
                We delete rejected grants when detected and expire credentials after three days without
                a successful renewal following expiry. Your manually chosen artists stay on your profile.</p>
            <h2>Cookies and embedded players</h2>
            <p>We use cookies for your login token and account ID, and browser session storage for temporary
                settings. Spotify players in listings and messages can load even if you have no linked account.
                Spotify receives your IP address and browser information and may place third-party cookies to
                collect browsing activity under its <a href="https://www.spotify.com/legal/privacy-policy/">privacy policy</a>.</p>
            <p>Use your browser?s privacy settings to clear site data or block third-party cookies.
                Blocking cookies may affect players. Clearing BandFounder cookies signs you out.</p>
            <a href="/terms">User agreement</a>
        </LegalPage>
    );
}

export function UserAgreement() {
    return (
        <LegalPage>
            <h1>BandFounder user agreement</h1>
            <p>Version 1</p>
            <p>By accepting, you agree to use BandFounder lawfully and share only material you have the right to post.
                BandFounder is responsible for this app. Third parties, including Spotify, have no liability
                for BandFounder or its operation to the extent allowed by law.</p>
            <h2>Spotify</h2>
            <p>BandFounder makes no promises, representations or warranties on Spotify?s behalf.
                We disclaim all implied warranties for Spotify?s platform, service and content,
                including merchantability, fitness for a particular purpose and non-infringement.</p>
            <p>You may not modify Spotify?s platform, service or content or create derivative works from them.
                To the fullest extent permitted by law, you may not decompile, reverse engineer, disassemble
                or otherwise convert them to source code or another human-readable form.</p>
            <p>Spotify is a third-party beneficiary of this agreement and may enforce it directly against you.</p>
            <a href="/privacy">Privacy policy</a>
        </LegalPage>
    );
}
