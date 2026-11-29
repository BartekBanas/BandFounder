import {fireEvent, render, screen, within} from '@testing-library/react';
import {MemoryRouter, Route, Routes} from 'react-router-dom';
import {afterEach, expect, it, vi} from 'vitest';
import {getAccount, getAccounts} from '../api/account';
import {getChatroom, getMyChatrooms, getUnreadSummary} from '../api/chatroom';
import {getMessagesFromChatroom} from '../api/messages';
import {UnreadMessagesProvider} from '../hooks/useUnreadMessages';
import {ChatRoom, ChatRoomType} from '../types/ChatRoom';
import {MessagesPage} from './MessagesPage';

vi.mock('../config', () => ({API_URL: 'https://example.test'}));
vi.mock('../hooks/authentication', () => ({getUserId: () => 'me'}));
vi.mock('../api/chatroom', async (importOriginal) => ({
    ...await importOriginal<typeof import('../api/chatroom')>(),
    getChatroom: vi.fn(),
    getMyChatrooms: vi.fn(),
    getUnreadSummary: vi.fn(),
    markChatroomRead: vi.fn().mockResolvedValue(undefined),
}));
vi.mock('../api/account', () => ({getAccount: vi.fn(), getAccounts: vi.fn()}));
vi.mock('../api/messages', () => ({getMessagesFromChatroom: vi.fn()}));
vi.mock('../components/common/AppLoader', () => ({AppLoader: () => null}));
vi.mock('../components/common/InteractiveUserAvatar', () => ({default: () => null}));

afterEach(() => vi.unstubAllGlobals());

it('loads older messages when the thread fits and returns to the list', async () => {
    vi.stubGlobal('WebSocket', class {
        close() {}
    });
    vi.stubGlobal('ResizeObserver', class {
        observe() {}
        disconnect() {}
    });
    const today = new Date();
    const yesterday = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 1, 12);
    const room: ChatRoom = {
        id: 'room',
        type: ChatRoomType.General,
        name: 'Jazz practice',
        membersIds: [],
        lastMessageSentDate: today.toISOString(),
    };
    vi.mocked(getAccounts).mockResolvedValue([]);
    vi.mocked(getAccount).mockResolvedValue({id: 'person', name: 'Musician', email: 'musician@example.test'});
    vi.mocked(getMyChatrooms).mockResolvedValue([room]);
    vi.mocked(getChatroom).mockResolvedValue(room);
    vi.mocked(getUnreadSummary).mockResolvedValue({rooms: [], totalUnread: 0});
    vi.mocked(getMessagesFromChatroom)
        .mockResolvedValueOnce(Array.from({length: 10}, (_, index) => ({
            id: `new-${index}`,
            senderId: 'person',
            sentDate: today.toISOString(),
            content: `New message ${index + 1}`,
        })))
        .mockResolvedValueOnce([
            {id: 'old', senderId: 'person', sentDate: yesterday.toISOString(), content: 'Old message'},
        ]);

    const {container} = render(
        <MemoryRouter initialEntries={['/messages']}>
            <UnreadMessagesProvider>
                <Routes>
                    <Route path="/messages/:id?" element={<MessagesPage/>}/>
                </Routes>
            </UnreadMessagesProvider>
        </MemoryRouter>,
    );
    const page = container.querySelector('#messagesPage');
    const conversation = await screen.findByRole('link', {name: /Jazz practice/});
    expect(within(conversation).getByRole('time')).toHaveAttribute('datetime', today.toISOString());
    expect(page).not.toHaveClass('has-selection');

    fireEvent.click(conversation);
    expect(page).toHaveClass('has-selection');
    expect(await screen.findByText('Yesterday')).toBeInTheDocument();
    expect(screen.getByText('Today')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('link', {name: 'Back to conversations'}));
    expect(page).not.toHaveClass('has-selection');
    expect(screen.getByRole('link', {name: /Jazz practice/})).not.toHaveAttribute('aria-current');
});
