import { useEffect, useState } from 'react';
import { clearToken, fetchCurrentUser, fetchRoleAccess, setToken } from './api';
import { AuthContext } from './auth-context';
import { removeItem } from '../shell/storage';
import { setAccess } from '../shell/nav';
import { LAST_ACTIVE } from './idle';

export function AuthProvider({ children }) {
    const [user, setUser] = useState(null);
    const [loading, setLoading] = useState(true);

    useEffect(() => {
        fetchCurrentUser()
            .then(async current => {
                if (!current) { clearToken(); return; }
                // Before the first page shows, so a page given to this role opens instead of bouncing.
                setAccess(await fetchRoleAccess());
                setUser(current);
            })
            .finally(() => setLoading(false));
    }, []);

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
        <AuthContext.Provider value={{ user, loading, login, logout, updateUser }}>
            {children}
        </AuthContext.Provider>
    );
}
