import React, {useEffect, useState} from 'react';
import {useNavigate} from 'react-router-dom';
import {Account} from "../../types/Account";
import './profile.css';
import {
    Autocomplete,
    Box,
    Button,
    Chip,
    CircularProgress,
    List,
    ListItem,
    Modal,
    Stack,
    TextField,
    Typography
} from "@mui/material";
import {muiDarkTheme} from "../../styles/muiDarkTheme";
import {useDisclosure} from "@mantine/hooks";
import {mantineErrorNotification} from "../common/mantineNotification";
import DeleteIcon from "@mui/icons-material/Delete";
import {
    addMyMusicianRole,
    deleteMyMusicianRole,
    getAccount,
    getAccountByUsername,
    getAccountMusicianRoles,
    getTopGenres
} from "../../api/account";
import {getMusicianRoles, getSelectedArtists} from "../../api/metadata";
import ProfileHeader from "./ProfileHeader";
import {openAccountMenu} from "../accountDrawer/UtilityDrawer";
import {createDirectChatroom, openDirectChatroomWithFallback} from "../../api/chatroom";

interface ProfileShowProps {
    username: string;
    isMyProfile: boolean;
    children: React.ReactNode;
}

const ProfileShow: React.FC<ProfileShowProps> = ({username, isMyProfile, children}) => {
    const navigate = useNavigate();
    const [guid, setGuid] = useState<string | undefined>(undefined);
    const [account, setAccount] = useState<Account | undefined>(undefined);
    const [topArtists, setTopArtists] = useState<string[]>([]);
    const [genres, setGenres] = useState<string[] | undefined>([]);
    const [roles, setRoles] = useState<string[]>([]);
    const [selectedRole, setSelectedRole] = useState<string | null>(null);
    const [opened, {close, open}] = useDisclosure(false);
    const [allRoles, setAllRoles] = useState<string[]>([]);
    const [deleting, setDeleting] = useState<string | null>(null);

    useEffect(() => {
        const fetchAccountId = async () => {
            setGuid((await getAccountByUsername(username)).id);
        };

        fetchAccountId();
    }, [username]);


    useEffect(() => {
        const fetchAccount = async () => {
            if (guid) {
                const result = await getAccount(guid);
                setAccount(result);
            }
        };

        const fetchTopArtists = async () => {
            if (guid) {
                const result = await getSelectedArtists(guid);
                setTopArtists(result);
            }
        }

        const fetchGenres = async () => {
            if (guid) {
                const result = await getTopGenres(guid);
                setGenres(result);
            }
        }

        fetchGenres();
        fetchTopArtists();
        fetchAccount();
        fetchProfileMusicianRoles();

        if (isMyProfile) {
            fetchMusicianRoles();
        }
    }, [guid, isMyProfile]);

    const handleMessage = async () => {
        try {
            let targetAccount = account;

            if (!targetAccount) {
                targetAccount = await getAccountByUsername(username);
                setAccount(targetAccount);
            }

            await openDirectChatroomWithFallback(
                targetAccount.id,
                () => createDirectChatroom(targetAccount.id),
                (chatroomId) => navigate(`/messages/${chatroomId}`)
            );
        } catch (e) {
            console.error("Error contacting profile owner:", e);
            mantineErrorNotification("An error occurred when trying to message " + (account?.name ?? username));
        }
    };

    const fetchProfileMusicianRoles = async () => {
        if (!guid) {
            return;
        }

        try {
            const rolesData = await getAccountMusicianRoles(guid);
            setRoles(rolesData);
        } catch (error) {
            console.error('Error fetching roles:', error);
        }
    };

    const fetchMusicianRoles = async (): Promise<void> => {
        try {
            const response = await getMusicianRoles();
            setAllRoles(response);
        } catch (error) {
            console.error('Error fetching roles:', error);
        }
    }

    const handleAddMusicianRole = async () => {
        if (!selectedRole || selectedRole.trim() === '') {
            mantineErrorNotification("Please enter a role before adding.");
            return;
        }

        await addMyMusicianRole(selectedRole);

        fetchProfileMusicianRoles();

        close();
    };
    const filteredRoles: string[] = allRoles.filter(musicianRole => !roles.includes(musicianRole));

    const handleDeleteRole = async (role: string) => {
        setDeleting(role);
        try {
            await deleteMyMusicianRole(role);
            fetchProfileMusicianRoles();
        } catch (error) {
            console.error(`Error deleting role ${role}:`, error);
        } finally {
            setDeleting(null);
        }
    };

    return (
        <div className="profileMain">
            {account && (
                <ProfileHeader
                    account={account}
                    isMyProfile={isMyProfile}
                    genres={genres ?? []}
                    topArtists={topArtists ?? []}
                    onMessage={handleMessage}
                    onEditProfile={openAccountMenu}
                />
            )}

            <aside className="profileTasteGrid">
                <section className="profile-card profile-taste-card custom-scrollbar">
                    <h3 className="profile-taste-card__title">Favorite artists</h3>
                    <div className="profile-taste-card__tags">
                        {topArtists && topArtists.length > 0 ? (
                            topArtists.map((artist) => (
                                <span
                                    key={artist}
                                    className="profile-taste-tag"
                                >
                                    {artist}
                                </span>
                            ))
                        ) : (
                            <span className="profile-taste-card__empty">No artists yet</span>
                        )}
                    </div>
                </section>

                <section className="profile-card profile-taste-card custom-scrollbar">
                    <h3 className="profile-taste-card__title">Top Genres</h3>
                    <div className="profile-taste-card__tags">
                        {genres && genres.length > 0 ? (
                            genres.map((genre, index) => (
                                <span key={index} className="profile-taste-tag">
                                    {genre}
                                </span>
                            ))
                        ) : (
                            <span className="profile-taste-card__empty">No genres yet</span>
                        )}
                    </div>
                </section>

                <section className="profile-card profile-taste-card profile-taste-card--roles custom-scrollbar">
                    <h3 className="profile-taste-card__title">Music Roles</h3>
                    {isMyProfile ? (
                        <>
                            <Box className="musicRolesList">
                                {roles.length > 0 ? (
                                    <List>
                                        {roles.map((role) => (
                                            <ListItem key={role}>
                                                <Chip
                                                    label={role}
                                                    onDelete={() => handleDeleteRole(role)}
                                                    deleteIcon={deleting === role ? <CircularProgress size={24}/> : <DeleteIcon/>}
                                                    disabled={deleting === role}
                                                    style={{margin: 0}}
                                                />
                                            </ListItem>
                                        ))}
                                    </List>
                                ) : (
                                    <span className="profile-taste-card__empty">No roles added yet</span>
                                )}
                            </Box>
                            <Button
                                className="profile-taste-card__add-btn"
                                variant="contained"
                                color="success"
                                size="medium"
                                onClick={open}
                            >
                                Add a musician role
                            </Button>
                        </>
                    ) : (
                        <div className="profile-taste-card__tags">
                            {roles.length > 0 ? (
                                roles.map((role) => (
                                    <span key={role} className="profile-taste-tag">
                                        {role}
                                    </span>
                                ))
                            ) : (
                                <span className="profile-taste-card__empty">No roles yet</span>
                            )}
                        </div>
                    )}
                </section>
            </aside>

            <div className="profileListings">{children}</div>

            {isMyProfile && (
                <Modal open={opened} onClose={close}>
                        <Box
                            sx={{
                                position: 'absolute',
                                top: '50%',
                                left: '50%',
                                transform: 'translate(-50%, -50%)',
                                width: 400,
                                bgcolor: muiDarkTheme.palette.background.default,
                                borderRadius: 2,
                                boxShadow: 24,
                                p: 4,
                                outline: 'none',
                            }}
                        >
                            <Typography variant="h6" align="center" sx={{mb: 3}}>
                                Add a new role
                            </Typography>

                            <Stack spacing={3} alignItems="center">
                                <Autocomplete
                                    options={filteredRoles}
                                    freeSolo
                                    onInputChange={(event, value) => setSelectedRole(value)}
                                    renderInput={(params) => (
                                        <TextField {...params} label="Musician Role" variant="outlined" fullWidth/>
                                    )}
                                    sx={{width: '90%'}}
                                />

                                <Button color="success" variant="contained" onClick={handleAddMusicianRole}>
                                    Add role
                                </Button>
                            </Stack>
                        </Box>
                </Modal>
            )}

        </div>
    );
};

export default ProfileShow;