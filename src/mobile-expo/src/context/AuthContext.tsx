import React, { createContext, useContext, useEffect, useState } from "react";
import { saludPassApi } from "../api/client";
import { tokenStorage } from "../services/tokenStorage";
import { LoginPayload, RegisterPayload, UserProfile } from "../types/auth";

interface AuthContextValue {
  user: UserProfile | null;
  isLoading: boolean;
  login: (payload: LoginPayload) => Promise<void>;
  register: (payload: RegisterPayload) => Promise<void>;
  logout: () => Promise<void>;
  refreshProfile: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | undefined>(undefined);

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const [user, setUser] = useState<UserProfile | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  useEffect(() => {
    (async () => {
      try {
        const token = await tokenStorage.getAccessToken();
        if (token) {
          const profile = await saludPassApi.getMe();
          setUser(profile);
        }
      } catch {
        await tokenStorage.clearTokens();
      } finally {
        setIsLoading(false);
      }
    })();
  }, []);

  const login = async (payload: LoginPayload) => {
    const auth = await saludPassApi.login(payload);
    await tokenStorage.saveTokens(auth.accessToken, auth.refreshToken);
    setUser(auth.user);
  };

  const register = async (payload: RegisterPayload) => {
    const auth = await saludPassApi.register(payload);
    await tokenStorage.saveTokens(auth.accessToken, auth.refreshToken);
    setUser(auth.user);
  };

  const logout = async () => {
    try {
      const refreshToken = await tokenStorage.getRefreshToken();
      if (refreshToken) {
        await saludPassApi.logout(refreshToken);
      }
    } finally {
      await tokenStorage.clearTokens();
      setUser(null);
    }
  };

  const refreshProfile = async () => {
    const profile = await saludPassApi.getMe();
    setUser(profile);
  };

  return (
    <AuthContext.Provider value={{ user, isLoading, login, register, logout, refreshProfile }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth debe usarse dentro de AuthProvider.");
  return ctx;
}
