import React, { useEffect, useState } from "react";
import {
  ActivityIndicator,
  Pressable,
  ScrollView,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";
import { ApiError, saludPassApi } from "../api/client";
import { colors } from "../theme/colors";
import { ClaimDetail, ClaimSummary, ClaimType } from "../types/claim";

interface Props {
  onBack: () => void;
}

const STATUS_COLORS: Record<string, { bg: string; fg: string }> = {
  RECIBIDO: { bg: "#E3F2F5", fg: "#0B5D6B" },
  EN_REVISION: { bg: "#FFF3DC", fg: "#8A5A00" },
  OBSERVADO: { bg: "#FDECEA", fg: "#A93226" },
  APROBADO: { bg: "#E6F6F0", fg: "#146C4E" },
  RECHAZADO: { bg: "#F5E6E8", fg: "#7A1C24" },
};

export function ClaimsScreen({ onBack }: Props) {
  const [claims, setClaims] = useState<ClaimSummary[]>([]);
  const [selected, setSelected] = useState<ClaimDetail | null>(null);
  const [firstPolicyId, setFirstPolicyId] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [type, setType] = useState<ClaimType>("AUTORIZACION_MEDICA");
  const [provider, setProvider] = useState("");
  const [summary, setSummary] = useState("");
  const [amount, setAmount] = useState("");

  const loadData = async () => {
    setLoading(true);
    setError(null);
    try {
      const [claimList, policies] = await Promise.all([
        saludPassApi.getMyClaims(),
        saludPassApi.getMyPolicies(),
      ]);
      setClaims(claimList);
      if (policies.length > 0) setFirstPolicyId(policies[0].id);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudieron cargar las solicitudes.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const openDetail = async (id: string) => {
    setError(null);
    try {
      const detail = await saludPassApi.getClaimDetail(id);
      setSelected(detail);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo abrir el detalle.");
    }
  };

  const handleCreate = async () => {
    if (!firstPolicyId || !provider.trim() || !summary.trim() || !amount.trim()) return;
    setError(null);
    try {
      const created = await saludPassApi.createClaim({
        policyId: firstPolicyId,
        type,
        providerName: provider.trim(),
        procedureSummary: summary.trim(),
        requestedAmountDop: Number(amount),
      });
      setProvider("");
      setSummary("");
      setAmount("");
      setSelected(created);
      await loadData();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo crear la solicitud.");
    }
  };

  const handleResubmit = async (claimId: string) => {
    setError(null);
    try {
      const updated = await saludPassApi.resubmitClaim(claimId, "Documentación actualizada desde app móvil.");
      setSelected(updated);
      await loadData();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo reenviar la solicitud.");
    }
  };

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <Pressable onPress={selected ? () => setSelected(null) : onBack} style={styles.backBtn}>
        <Text style={styles.backText}>{selected ? "← Volver al listado" : "← Volver"}</Text>
      </Pressable>

      <Text style={styles.title}>Autorizaciones y Reembolsos</Text>
      {loading ? <ActivityIndicator size="large" color={colors.primary} /> : null}
      {error ? <Text style={styles.error}>{error}</Text> : null}

      {selected ? (
        <View style={styles.card}>
          <Text style={styles.cardTitle}>{selected.claimNumber}</Text>
          <Text style={styles.meta}>Estado: {selected.status}</Text>
          <Text style={styles.meta}>Centro / Proveedor: {selected.providerName}</Text>
          <Text style={styles.meta}>Procedimiento: {selected.procedureSummary}</Text>
          <Text style={styles.meta}>
            Solicitado: RD${selected.requestedAmountDop.toLocaleString()}
            {selected.approvedAmountDop ? ` · Aprobado: RD$${selected.approvedAmountDop.toLocaleString()}` : ""}
          </Text>
          {selected.reviewerNotes ? (
            <Text style={styles.noteBox}>Nota del analista: {selected.reviewerNotes}</Text>
          ) : null}

          <Text style={styles.subHeading}>Historial de estados</Text>
          {selected.history.map((h) => (
            <Text key={h.id} style={styles.historyItem}>
              • {h.fromStatus ? `${h.fromStatus} → ` : ""}
              {h.toStatus} ({h.changedByRole}){h.notes ? `: ${h.notes}` : ""}
            </Text>
          ))}

          {selected.status === "OBSERVADO" ? (
            <Pressable style={styles.primaryBtn} onPress={() => handleResubmit(selected.id)}>
              <Text style={styles.primaryBtnText}>Reenviar a revisión</Text>
            </Pressable>
          ) : null}
        </View>
      ) : (
        <>
          {claims.map((c) => {
            const palette = STATUS_COLORS[c.status] ?? { bg: "#EEE", fg: "#333" };
            return (
              <Pressable key={c.id} style={styles.card} onPress={() => openDetail(c.id)}>
                <View style={styles.rowBetween}>
                  <Text style={styles.cardTitle}>{c.claimNumber}</Text>
                  <Text style={[styles.badge, { backgroundColor: palette.bg, color: palette.fg }]}>
                    {c.status}
                  </Text>
                </View>
                <Text style={styles.meta}>{c.providerName} · {c.type}</Text>
                <Text style={styles.meta}>
                  RD${c.requestedAmountDop.toLocaleString()} · {c.attachmentsCount} adjunto(s)
                </Text>
              </Pressable>
            );
          })}

          {firstPolicyId ? (
            <View style={styles.card}>
              <Text style={styles.cardTitle}>Nueva solicitud</Text>
              <View style={styles.relRow}>
                {(["AUTORIZACION_MEDICA", "REEMBOLSO"] as const).map((t) => (
                  <Pressable
                    key={t}
                    onPress={() => setType(t)}
                    style={[styles.chip, type === t && styles.chipActive]}
                  >
                    <Text style={[styles.chipText, type === t && styles.chipTextActive]}>{t}</Text>
                  </Pressable>
                ))}
              </View>
              <TextInput style={styles.input} placeholder="Clínica / Laboratorio" value={provider} onChangeText={setProvider} />
              <TextInput style={styles.input} placeholder="Descripción del procedimiento" value={summary} onChangeText={setSummary} />
              <TextInput style={styles.input} keyboardType="numeric" placeholder="Monto solicitado (DOP)" value={amount} onChangeText={setAmount} />
              <Pressable style={styles.primaryBtn} onPress={handleCreate}>
                <Text style={styles.primaryBtnText}>Enviar solicitud</Text>
              </Pressable>
            </View>
          ) : null}
        </>
      )}
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  container: { flexGrow: 1, padding: 20, paddingTop: 56, backgroundColor: colors.background },
  backBtn: { marginBottom: 12 },
  backText: { color: colors.primary, fontWeight: "700", fontSize: 15 },
  title: { fontSize: 22, fontWeight: "800", color: colors.text, marginBottom: 14 },
  error: { color: colors.danger, marginBottom: 12, fontSize: 13 },
  card: { backgroundColor: colors.surface, borderRadius: 14, padding: 16, borderWidth: 1, borderColor: colors.border, marginBottom: 12 },
  rowBetween: { flexDirection: "row", justifyContent: "space-between", alignItems: "center", marginBottom: 4 },
  cardTitle: { fontSize: 15, fontWeight: "700", color: colors.primary },
  badge: { fontSize: 10, fontWeight: "800", paddingHorizontal: 10, paddingVertical: 4, borderRadius: 12 },
  meta: { fontSize: 13, color: colors.text, marginTop: 3 },
  noteBox: { backgroundColor: "#FFF3DC", color: "#6E4700", padding: 10, borderRadius: 8, marginTop: 10, fontSize: 13 },
  subHeading: { fontSize: 13, fontWeight: "700", color: colors.text, marginTop: 14, marginBottom: 6 },
  historyItem: { fontSize: 12, color: colors.textMuted, marginBottom: 4 },
  relRow: { flexDirection: "row", gap: 8, marginVertical: 10 },
  chip: { borderWidth: 1, borderColor: colors.border, borderRadius: 16, paddingHorizontal: 10, paddingVertical: 6 },
  chipActive: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { fontSize: 10, fontWeight: "700", color: colors.textMuted },
  chipTextActive: { color: "#FFFFFF" },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 8, padding: 10, marginBottom: 8, backgroundColor: "#FAFDFE" },
  primaryBtn: { backgroundColor: colors.primary, borderRadius: 10, padding: 12, alignItems: "center", marginTop: 8 },
  primaryBtnText: { color: "#FFFFFF", fontWeight: "700", fontSize: 14 },
});
