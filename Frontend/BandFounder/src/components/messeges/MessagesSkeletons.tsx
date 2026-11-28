import {FC, ReactNode} from "react";
import {Skeleton} from "@mui/material";
import "./MessagesSkeletons.css";

// One entry per placeholder row. Fixed widths keep the layout stable between renders.
const LIST_LINE_WIDTHS = ['62%', '48%', '70%', '55%', '66%', '44%'];

const THREAD_LINE_WIDTHS = [220, 300, 160, 260, 210, 120];

export const ConversationListSkeleton: FC = () => (
    <div className="conversationListSkeleton" role="status" aria-label="Loading conversations">
        {LIST_LINE_WIDTHS.map((width, index) => (
            <div className="conversationSkeletonRow" key={index}>
                <Skeleton variant="circular" width={44} height={44}/>
                <div className="conversationSkeletonText">
                    <Skeleton variant="text" width={width} height={20}/>
                    <Skeleton variant="text" width={64} height={14}/>
                </div>
            </div>
        ))}
    </div>
);

interface ConversationPaneSkeletonProps {
    backButton: ReactNode;
}

export const ConversationPaneSkeleton: FC<ConversationPaneSkeletonProps> = ({backButton}) => (
    <div id="mainSelectedConversation" className="conversationPaneSkeleton" role="status"
         aria-label="Loading conversation">
        <header className="conversationHeader">
            {backButton}
            <div className="conversationHeaderIdentity">
                <Skeleton variant="text" width={180} height={24}/>
            </div>
        </header>
        <div className="conversationSkeletonThread">
            {THREAD_LINE_WIDTHS.map((width) => (
                <div className="messageRow" key={width}>
                    <div className="messageAvatarGutter">
                        <Skeleton variant="circular" width={40} height={40}/>
                    </div>
                    <div className="messageBody">
                        <Skeleton variant="text" width={120} height={20}/>
                        <Skeleton variant="text" width={width} height={20} sx={{maxWidth: '100%'}}/>
                    </div>
                </div>
            ))}
        </div>
        <div className="conversationSkeletonComposer">
            <Skeleton variant="rounded" height={44} sx={{flex: 1, borderRadius: '20px'}}/>
            <Skeleton variant="circular" width={44} height={44}/>
        </div>
    </div>
);
