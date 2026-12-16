import {FC} from "react";
import {useRoutes} from "react-router-dom";
import {MainPage} from "./MainPage";
import {SpotifyConnectionPage} from "./SpotifyConnectionPage";
import {LoginPage} from "./LoginPage";
import {RegisterPage} from "./RegisterPage";
import {ForgotPasswordPage} from "./ForgotPasswordPage";
import {ResetPasswordPage} from "./ResetPasswordPage";
import {VerifyEmailPage} from "./VerifyEmailPage";
import {ProfilePage} from "./ProfilePage";
import {Main} from "./layout/Main";
import {useIsAuthenticated} from "../hooks/authentication";
import {ProfilePageOwner} from "./ProfilePageOwner";
import {MessagesPage} from "./MessagesPage";
import {RediractionPage} from "./RediractionPage";

import {PrivacyPolicy, UserAgreement} from "./LegalPages";

const legalRoutes = [
    {path: '/privacy', element: <PrivacyPolicy/>},
    {path: '/terms', element: <UserAgreement/>},
];

const publicRoutes = [
    ...legalRoutes,
    {
        path: "/",
        children: [
            {
                path: '/',
                element: <LoginPage/>
            },
            {
                path: '/register',
                element: <RegisterPage/>
            },
            {
                path: '/forgot-password',
                element: <ForgotPasswordPage/>
            },
            {
                path: '/reset-password',
                element: <ResetPasswordPage/>
            },
            {
                path: '/verify-email',
                element: <VerifyEmailPage/>
            },
            {
                path: '*',
                element: <LoginPage/>
            }
        ]
    }
];

const privateRoutes = [
...legalRoutes,
{
    path: '/verify-email',
    element: <VerifyEmailPage/>
},
{
    path: '/',
    element: <Main/>,
    children: [
        {
            path: '/',
            element: <MainPage/>
        },
        {
            path: '/home',
            element: <MainPage/>
        },
        {
            path: '/profile/:username',
            element: <ProfilePage/>
        },
        {
            path: '/profile',
            element: <ProfilePageOwner/>
        },
        {
            path: '/spotifyConnection/callback/',
            element: <SpotifyConnectionPage/>
        },
        {
            path: '/messages',
            element: <MessagesPage/>
        },
        {
            path: '/messages/:id',
            element: <MessagesPage/>
        },
        {
            path: '*',
            element: <RediractionPage/>
        },
    ]
}]

export const Routing: FC = function () {
    const isAuthenticated = useIsAuthenticated();
    let routes;

    if (isAuthenticated) {
        routes = privateRoutes;
    } else {
        routes = publicRoutes;
    }

    return useRoutes(routes);
};