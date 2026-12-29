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
import { PolicyDetail, PolicySummary } from "../types/policy";

interface Props {
  onBack: () => void;
  onOpenCard: (policyId: string) => void;
}

export function PoliciesScreen({ onBack, onOpenCard }: Props) {
  const [policies, setPolicies] = useState<PolicySummary[]>([]);
  const [selected, setSelected] = useState<PolicyDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [depName, setDepName] = useState("");
  const [depDoc, setDepDoc] = useState("");
  const [depBirth, setDepBirth] = useState("2018-06-15");
  const [depRel, setDepRel] = useState<"CONYUGE" | "HIJO" | "PADRE" | "MADRE">("HIJO");

  const loadPolicies = async () => {
    setLoading(true);
    setError(null);
    try {
      const list = await saludPassApi.getMyPolicies();
      setPolicies(list);
      if (list.length > 0) {
        const detail = await saludPassApi.getPolicyDetail(list[0].id);
        setSelected(detail);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudieron cargar las pólizas.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadPolicies();
  }, []);

  const handleAddDependent = async () => {
    if (!selected || !depName.trim()) return;
    setError(null);
    try {
      await saludPassApi.addDependent(selected.id, {
        fullName: depName.trim(),
        documentId: depDoc.trim() || undefined,
        relationship: depRel,
        birthDate: depBirth.trim(),
      });
      setDepName("");
      setDepDoc("");
      const updated = await saludPassApi.getPolicyDetail(selected.id);
      setSelected(updated);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo agregar el dependiente.");
    }
  };

  const handleRemoveDependent = async (dependentId: string) => {
    if (!selected) return;
    setError(null);
    try {
      await saludPassApi.removeDependent(selected.id, dependentId);
      const updated = await saludPassApi.getPolicyDetail(selected.id);
      setSelected(updated);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo desactivar el dependiente.");
    }
  };

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <Pressable onPress={onBack} style={styles.backBtn}>
        <Text style={styles.backText}>← Volver</Text>
      </Pressable>

      <Text style={styles.title}>Mis Pólizas y Dependientes</Text>
      {loading ? <ActivityIndicator size="large" color={colors.primary} /> : null}
      {error ? <Text style={styles.error}>{error}</Text> : null}

      {!loading && policies.length === 0 ? (
        <View style={styles.card}>
          <Text style={styles.muted}>Aún no tienes pólizas asignadas.</Text>
        </View>
      ) : null}

      {selected ? (
        <>
          <View style={styles.card}>
            <View style={styles.rowBetween}>
              <Text style={styles.cardTitle}>{selected.plan.name}</Text>
              <Text style={styles.status}>{selected.status}</Text>
            </View>
            <Text style={styles.meta}>Póliza: {selected.policyNumber}</Text>
            <Text style={styles.meta}>Carnet: {selected.memberCardCode}</Text>
            <Text style={styles.meta}>
              Cobertura anual: RD${selected.plan.annualCoverageLimitDop.toLocaleString()} · Copago {selected.plan.copayPercent}%
            </Text>

            <Pressable style={styles.primaryBtn} onPress={() => onOpenCard(selected.id)}>
              <Text style={styles.primaryBtnText}>Ver carnet digital (QR offline)</Text>
            </Pressable>
          </View>

          <View style={styles.card}>
            <Text style={styles.cardTitle}>
              Dependientes ({selected.dependents.filter((d) => d.isActive).length}/{selected.plan.maxDependents})
            </Text>
            {selected.dependents.map((dep) => (
              <View key={dep.id} style={styles.depRow}>
                <View style={{ flex: 1 }}>
                  <Text style={[styles.depName, !dep.isActive && styles.depInactive]}>
                    {dep.fullName} ({dep.relationship})
                  </Text>
                  <Text style={styles.depMeta}>
                    {dep.memberCardCode} · {dep.isActive ? "Activo" : "Inactivo"}
                  </Text>
                </View>
                {dep.isActive ? (
                  <Pressable onPress={() => handleRemoveDependent(dep.id)}>
                    <Text style={styles.removeText}>Baja</Text>
                  </Pressable>
                ) : null}
              </View>
            ))}

            <Text style={styles.subHeading}>Agregar dependiente</Text>
            <TextInput style={styles.input} placeholder="Nombre completo" value={depName} onChangeText={setDepName} />
            <TextInput style={styles.input} placeholder="Cédula (opcional para menores)" value={depDoc} onChangeText={setDepDoc} />
            <TextInput style={styles.input} placeholder="Fecha nacimiento (YYYY-MM-DD)" value={depBirth} onChangeText={setDepBirth} />
            <View style={styles.relRow}>
              {(["CONYUGE", "HIJO", "PADRE", "MADRE"] as const).map((rel) => (
                <Pressable
                  key={rel}
                  onPress={() => setDepRel(rel)}
                  style={[styles.relChip, depRel === rel && styles.relChipActive]}
                >
                  <Text style={[styles.relText, depRel === rel && styles.relTextActive]}>{rel}</Text>
                </Pressable>
              ))}
            </View>
            <Pressable style={styles.secondaryBtn} onPress={handleAddDependent}>
              <Text style={styles.secondaryBtnText}>Registrar dependiente</Text>
            </Pressable>
          </View>
        </>
      ) : null}
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  container: { flexGrow: 1, padding: 20, paddingTop: 56, backgroundColor: colors.background },
  backBtn: { marginBottom: 12 },
  backText: { color: colors.primary, fontWeight: "700", fontSize: 15 },
  title: { fontSize: 22, fontWeight: "800", color: colors.text, marginBottom: 14 },
  error: { color: colors.danger, marginBottom: 12, fontSize: 13 },
  muted: { color: colors.textMuted, fontSize: 14 },
  card: { backgroundColor: colors.surface, borderRadius: 14, padding: 16, borderWidth: 1, borderColor: colors.border, marginBottom: 14 },
  rowBetween: { flexDirection: "row", justifyContent: "space-between", alignItems: "center", marginBottom: 6 },
  cardTitle: { fontSize: 16, fontWeight: "700", color: colors.primary },
  status: { fontSize: 11, fontWeight: "800", color: colors.accent, backgroundColor: "#E6F6F0", paddingHorizontal: 10, paddingVertical: 4, borderRadius: 12 },
  meta: { fontSize: 13, color: colors.text, marginTop: 4 },
  primaryBtn: { backgroundColor: colors.primary, borderRadius: 10, padding: 12, alignItems: "center", marginTop: 14 },
  primaryBtnText: { color: "#FFFFFF", fontWeight: "700", fontSize: 14 },
  depRow: { flexDirection: "row", alignItems: "center", paddingVertical: 10, borderBottomWidth: 1, borderBottomColor: colors.border },
  depName: { fontSize: 14, fontWeight: "600", color: colors.text },
  depInactive: { textDecorationLine: "line-through", color: colors.textMuted },
  depMeta: { fontSize: 12, color: colors.textMuted },
  removeText: { color: colors.danger, fontWeight: "700", fontSize: 13 },
  subHeading: { fontSize: 13, fontWeight: "700", color: colors.text, marginTop: 16, marginBottom: 6 },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 8, padding: 10, marginBottom: 8, backgroundColor: "#FAFDFE" },
  relRow: { flexDirection: "row", flexWrap: "wrap", gap: 8, marginBottom: 12 },
  relChip: { borderWidth: 1, borderColor: colors.border, borderRadius: 16, paddingHorizontal: 10, paddingVertical: 5 },
  relChipActive: { backgroundColor: colors.primary, borderColor: colors.primary },
  relText: { fontSize: 11, fontWeight: "700", color: colors.textMuted },
  relTextActive: { color: "#FFFFFF" },
  secondaryBtn: { borderWidth: 1, borderColor: colors.primary, borderRadius: 10, padding: 12, alignItems: "center" },
  secondaryBtnText: { color: colors.primary, fontWeight: "700", fontSize: 14 },
});
