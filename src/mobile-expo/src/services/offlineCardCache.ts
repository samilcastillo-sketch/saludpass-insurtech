import * as SecureStore from "expo-secure-store";
import { DigitalCard } from "../types/policy";

const CACHED_CARD_KEY = "saludpass.offline_digital_card";

export interface CachedDigitalCard {
  card: DigitalCard;
  cachedAt: string;
}

/**
 * Caché cifrada local (Keystore/Keychain) del carnet digital firmado con HMAC-SHA256.
 * Permite mostrar el código verificable incluso sin conexión a internet.
 */
export const offlineCardCache = {
  async save(card: DigitalCard): Promise<CachedDigitalCard> {
    const entry: CachedDigitalCard = {
      card,
      cachedAt: new Date().toISOString(),
    };
    await SecureStore.setItemAsync(CACHED_CARD_KEY, JSON.stringify(entry));
    return entry;
  },

  async load(): Promise<CachedDigitalCard | null> {
    const raw = await SecureStore.getItemAsync(CACHED_CARD_KEY);
    if (!raw) return null;
    try {
      return JSON.parse(raw) as CachedDigitalCard;
    } catch {
      return null;
    }
  },

  async clear(): Promise<void> {
    await SecureStore.deleteItemAsync(CACHED_CARD_KEY);
  },
};
