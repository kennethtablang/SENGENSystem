import { useEffect, useState } from 'react';
import { clearToken, fetchCurrentUser, fetchRoleAccess, getToken, setToken } from './api';
import { AuthContext } from './auth-context';
import { removeItem } from '../shell/storage';
import { setAccess } from '../shell/nav';
import { LAST_ACTIVE } from './idle';

export function AuthProvider({ children }) {
    const [user, setUser] = useState(null);
    const [loading, setLoading] = useState(true);
    const [unreachable, setUnreachable] = useState(false); // still loading, because nothing answers

    useEffect(() => {
        let active = true;
        let timer = null;
        const check = async (wait = 2000) => {
            try {
                const current = await fetchCurrentUser();
                if (!active) return;
                if (!current) clearToken();
                else {
                    // Before the first page shows, so a page given to this role opens instead of bouncing.
                    setAccess(await fetchRoleAccess());
                    if (!active) return;
                    setUser(current);
                }
                setUnreachable(false);
                setLoading(false);
            } catch {
                if (!active) return;
                setUnreachable(true);
                timer = setTimeout(() => check(Math.min(wait * 2, 15000)), wait);
            }
        };
        check();
        return () => { active = false; clearTimeout(timer); };
    }, []);

    // A page the browser kept in memory must not go on showing an account that has since signed out,
    // or been replaced by someone else's sign-in on the same computer. Back after signing out brings
    // such a page back as it was; so does another tab signing out. Hide it and start again from what is
    // stored now.
    useEffect(() => {
        const shownFor = getToken();
        const recheck = () => {
            if (getToken() === shownFor) return;
            document.documentElement.style.visibility = 'hidden';
            window.location.reload();
        };
        const onShow = event => { if (event.persisted) recheck(); };
        const onStorage = event => { if (event.key === null || event.key === 'sengen.token') recheck(); };
        window.addEventListener('pageshow', onShow);
        window.addEventListener('storage', onStorage);
        return () => {
            window.removeEventListener('pageshow', onShow);
            window.removeEventListener('storage', onStorage);
        };
    }, [user]);

    // `access` is read before this, so everything below lands in one render with the navigation that follows.
    const login = (token, loggedInUser, access) => {
        removeItem(LAST_ACTIVE); // a new sign-in starts a new idle clock
        setToken(token);
        setAccess(access);
        setUser(loggedInUser);
    };

    const logout = () => {
        clearToken();
        setAccess(null);
        setUser(null);
    };

    // Refresh the in-memory user after profile edits.
    const updateUser = (updated) => setUser(updated);

    return (
        <AuthContext.Provider value={{ user, loading, unreachable, login, logout, updateUser }}>
            {children}
        </AuthContext.Provider>
    );
}
