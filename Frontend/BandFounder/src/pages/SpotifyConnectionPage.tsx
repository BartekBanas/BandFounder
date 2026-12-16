import {Center, Loader} from "@mantine/core";
import {useEffect, useRef} from "react";
import {useNavigate} from "react-router-dom";
import {linkAccountWithSpotifyFromCode} from "../components/accountDrawer/spotifyConnection/spotifyConnection";

export function SpotifyConnectionPage() {
    const navigate = useNavigate();

    const started = useRef(false);
    useEffect(() => {
        if (started.current) return;
        started.current = true;
        void linkAccountWithSpotifyFromCode().finally(() => navigate("/home", {replace: true}));
    }, [navigate]);

    return (
        <div className="App">
            <Center style={{minHeight: '100vh'}}>
                <Loader size={100}/>
            </Center>
        </div>
    );
}