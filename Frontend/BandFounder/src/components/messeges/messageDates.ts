const DAY_MS = 24 * 60 * 60 * 1000;

export function isSameDay(a: Date, b: Date): boolean {
    return a.getFullYear() === b.getFullYear() &&
        a.getMonth() === b.getMonth() &&
        a.getDate() === b.getDate();
}

function startOfDay(date: Date): number {
    return new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime();
}

// Conversation list: clock time for today, weekday within the last week, otherwise a short date.
export function formatListTimestamp(date: Date, now: Date): string {
    if (isSameDay(date, now)) {
        return date.toLocaleTimeString([], {hour: '2-digit', minute: '2-digit'});
    }

    const daysAgo = Math.round((startOfDay(now) - startOfDay(date)) / DAY_MS);
    if (daysAgo < 7) {
        return date.toLocaleDateString([], {weekday: 'short'});
    }

    return date.toLocaleDateString([], {day: 'numeric', month: 'short'});
}

// Message thread day divider: "Today", "Yesterday", or a full date.
export function formatDayDividerLabel(date: Date, now: Date): string {
    if (isSameDay(date, now)) {
        return 'Today';
    }

    const yesterday = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1);
    if (isSameDay(date, yesterday)) {
        return 'Yesterday';
    }

    return date.toLocaleDateString([], {
        weekday: 'long',
        day: 'numeric',
        month: 'long',
        year: date.getFullYear() === now.getFullYear() ? undefined : 'numeric',
    });
}
