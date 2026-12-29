import React, { useEffect, useState } from "react";
import { ActivityIndicator, Pressable, ScrollView, StyleSheet, Text, View } from "react-native";
import { saludPassApi } from "../api/client";
import { offlineCardCache } from "../services/offlineCardCache";
import { colors } from "../theme/colors";
import { DigitalCard } from "../types/policy";

interface Props {
  policyId: string;
  onBack: () => void;
}

export function DigitalCardScreen({ policyId, onBack }: Props) {
  const [card, setCard] = useState<DigitalCard | null>(null);
  const [isOffline, setIsOffline] = useState(false);
  const [cachedAt, setCachedAt] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  const syncCard = async () => {
    setLoading(true);
    try {
      const fresh = await saludPassApi.getDigitalCard(policyId);
      const cached = await offlineCardCache.save(fresh);
      setCard(fresh);
      setCachedAt(cached.cachedAt);
      setIsOffline(false);
    } catch {
      const fallback = await offlineCardCache.load();
      if (fallback) {
        setCard(fallback.card);
        setCachedAt(fallback.cachedAt);
        setIsOffline(true);
      }
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    syncCard();
  }, [policyId]);

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <Pressable onPress={onBack} style={styles.backBtn}>
        <Text style={styles.backText}>← Volver</Text>
      </Pressable>

      <Text style={styles.title}>Carnet Digital Verificable</Text>

      {loading ? <ActivityIndicator size="large" color={colors.primary} /> : null}

      {card ? (
        <View style={styles.card}>
          <View style={styles.cardHeader}>
            <Text style={styles.brand}>SaludPass</Text>
            <Text style={styles.status}>{card.status}</Text>
          </View>

          <Text style={styles.planName}>{card.planName}</Text>
          <Text style={styles.memberCode}>{card.memberCardCode}</Text>

          <Text style={styles.label}>Titular</Text>
          <Text style={styles.value}>{card.holderName}</Text>

          <View style={styles.grid}>
            <View style={{ flex: 1 }}>
              <Text style={styles.label}>Cédula</Text>
              <Text style={styles.value}>{card.holderMaskedDocumentId}</Text>
            </View>
            <View style={{ flex: 1 }}>
              <Text style={styles.label}>Póliza</Text>
              <Text style={styles.value}>{card.policyNumber}</Text>
            </View>
          </View>

          <View style={styles.qrBox}>
            <Text style={styles.qrTitle}>Código QR Firmado (HMAC-SHA256)</Text>
            <Text style={styles.verCode}>{card.verificationCode}</Text>
            <Text style={styles.payloadPreview} numberOfLines={3}>
              {card.qrPayload}
            </Text>
            <Text style={styles.qrNote}>
              Válido offline hasta: {new Date(card.offlineValidUntil).toLocaleString()}
            </Text>
          </View>

          <Text style={styles.depsTitle}>
            Dependientes cubiertos: {card.coveredDependentNames.length > 0 ? card.coveredDependentNames.join(", ") : "Ninguno"}
          </Text>
        </View>
      ) : null}

      <View style={[styles.syncBanner, isOffline ? styles.offlineBanner : styles.onlineBanner]}>
        <Text style={styles.syncText}>
          {isOffline
            ? `Modo sin conexión — usando copia cifrada (${cachedAt ? new Date(cachedAt).toLocaleString() : "local"})`
            : `Sincronizado en Keystore/Keychain (${cachedAt ? new Date(cachedAt).toLocaleString() : "ahora"})`}
        </Text>
      </View>

      <Pressable style={styles.refreshBtn} onPress={syncCard}>
        <Text style={styles.refreshText}>Actualizar firma del carnet</Text>
      </Pressable>
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  container: { flexGrow: 1, padding: 20, paddingTop: 56, backgroundColor: colors.background },
  backBtn: { marginBottom: 12 },
  backText: { color: colors.primary, fontWeight: "700", fontSize: 15 },
  title: { fontSize: 22, fontWeight: "800", color: colors.text, marginBottom: 14 },
  card: { backgroundColor: colors.primary, borderRadius: 20, padding: 20, shadowColor: "#000", shadowOpacity: 0.12, shadowRadius: 12, elevation: 4 },
  cardHeader: { flexDirection: "row", justifyContent: "space-between", alignItems: "center" },
  brand: { color: "#FFFFFF", fontSize: 20, fontWeight: "800" },
  status: { backgroundColor: colors.accent, color: "#FFFFFF", fontWeight: "800", fontSize: 11, paddingHorizontal: 10, paddingVertical: 4, borderRadius: 12 },
  planName: { color: "#D6ECEF", fontSize: 13, marginTop: 14 },
  memberCode: { color: "#FFFFFF", fontSize: 22, fontWeight: "800", letterSpacing: 1.5, marginTop: 2, marginBottom: 12 },
  label: { color: "#B8DCE2", fontSize: 11, textTransform: "uppercase", marginTop: 6 },
  value: { color: "#FFFFFF", fontSize: 15, fontWeight: "600" },
  grid: { flexDirection: "row", marginTop: 4 },
  qrBox: { backgroundColor: "#FFFFFF", borderRadius: 14, padding: 14, marginTop: 18, alignItems: "center" },
  qrTitle: { fontSize: 11, fontWeight: "700", color: colors.textMuted },
  verCode: { fontSize: 28, fontWeight: "900", letterSpacing: 4, color: colors.primaryDark, marginVertical: 8 },
  payloadPreview: { fontSize: 10, color: colors.textMuted, textAlign: "center", fontFamily: "monospace" },
  qrNote: { fontSize: 11, color: colors.accent, fontWeight: "600", marginTop: 8 },
  depsTitle: { color: "#E6F4F6", fontSize: 12, marginTop: 14 },
  syncBanner: { borderRadius: 10, padding: 12, marginTop: 14 },
  onlineBanner: { backgroundColor: "#E6F6F0" },
  offlineBanner: { backgroundColor: "#FFF3DC" },
  syncText: { fontSize: 12, color: colors.text, textAlign: "center", fontWeight: "600" },
  refreshBtn: { borderWidth: 1, borderColor: colors.primary, borderRadius: 10, padding: 13, alignItems: "center", marginTop: 12 },
  refreshText: { color: colors.primary, fontWeight: "700", fontSize: 14 },
});
