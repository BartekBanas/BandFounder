# Spotify setup

1. Set the API?s `FRONTEND_BASE_URL` to the public frontend origin, such as `https://app.example.org`. Register the exact address `https://app.example.org/spotifyConnection/callback/` with Spotify, including the final slash. For local development use `http://127.0.0.1:3000` and register `http://127.0.0.1:3000/spotifyConnection/callback/`.
2. Supply the API?s private `spotifyAppCredentials.json` with the app?s `ClientId` and `ClientSecret`. Keep it out of source control. Serve the frontend at the configured origin and route callback requests to the SPA.
3. Keep authorization and callback API requests on the same instance. Each instance holds one-time state in memory for ten minutes. Restarting it during authorization requires starting again.
4. Set `VITE_PRIVACY_EMAIL` before building the frontend to replace the maintainer link. Review the privacy policy and user agreement with the operator before launch.

## Upgrade

Stop older app instances before migrating. The migration removes imported artists, genre enrichment and ambiguous account links, including shared legacy names. Members can re-enter favorites in Account. The migration cannot reconstruct deleted data. Older application backups restore neither Spotify tokens nor mixed artist lists. New backups include only manually selected artists.

Keep the API running for hourly grant checks. Monitor retention worker failures. A rejected grant is removed immediately. After three days past token expiry, the worker removes unverified connections even during an outage. Users can reconnect.

Application backups omit Spotify credentials. Retire legacy exports and handle raw database snapshots separately. Exclude credentials from snapshots or purge them before bringing a restored database online. Do not serve traffic from an unmigrated restore.
