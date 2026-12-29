import React, { useEffect, useState } from "react";
import { Pressable, ScrollView, StyleSheet, Text, View } from "react-native";
import { saludPassApi } from "../api/client";
import { useAuth } from "../context/AuthContext";
import { colors } from "../theme/colors";
import { AnalystOverview } from "../types/auth";
import { ClaimsScreen } from "./ClaimsScreen";
import { DigitalCardScreen } from "./DigitalCardScreen";
import { PaymentsScreen } from "./PaymentsScreen";
import { PoliciesScreen } from "./PoliciesScreen";

export function HomeScreen() {
  const { user, logout } = useAuth();
  const [overview, setOverview] = useState<AnalystOverview | null>(null);
  const [view, setView] = useState<"home" | "policies" | "card" | "claims" | "payments">("home");
  const [activePolicyId, setActivePolicyId] = useState<string | null>(null);

  const canViewBackoffice = user?.role === "ANALISTA" || user?.role === "AUDITOR";

  useEffect(() => {
    if (!canViewBackoffice) return;
    saludPassApi
      .getBackofficeOverview()
      .then(setOverview)
      .catch(() => setOverview(null));
  }, [canViewBackoffice]);

  if (!user) return null;

  if (view === "policies") {
    return (
      <PoliciesScreen
        onBack={() => setView("home")}
        onOpenCard={(policyId) => {
          setActivePolicyId(policyId);
          setView("card");
        }}
      />
    );
  }

  if (view === "card" && activePolicyId) {
    return <DigitalCardScreen policyId={activePolicyId} onBack={() => setView("policies")} />;
  }

  if (view === "claims") {
    return <ClaimsScreen onBack={() => setView("home")} />;
  }

  if (view === "payments") {
    return <PaymentsScreen onBack={() => setView("home")} />;
  }

  const badgeBg =
    user.role === "AUDITOR"
      ? colors.badgeAuditor
      : user.role === "ANALISTA"
      ? colors.badgeAnalista
      : colors.badgeAfiliado;

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <View style={styles.header}>
        <Text style={styles.greeting}>Hola, {user.fullName}</Text>
        <View style={[styles.badge, { backgroundColor: badgeBg }]}>
          <Text style={styles.badgeText}>{user.role}</Text>
        </View>
      </View>

      <View style={styles.card}>
        <Text style={styles.cardTitle}>Identidad verificada</Text>
        <Text style={styles.row}>Correo: {user.email}</Text>
        <Text style={styles.row}>Cédula enmascarada: {user.maskedDocumentId}</Text>
        <Text style={styles.row}>Sesión: JWT + Refresh Token rotativo (SecureStore)</Text>
      </View>

      <Pressable style={styles.actionCard} onPress={() => setView("policies")}>
        <Text style={styles.actionTitle}>Mis Pólizas y Carnet Digital →</Text>
        <Text style={styles.actionSub}>
          Consulta coberturas, gestiona dependientes y abre tu QR firmado offline.
        </Text>
      </Pressable>

      <Pressable style={styles.claimsCard} onPress={() => setView("claims")}>
        <Text style={styles.claimsTitle}>Autorizaciones y Reembolsos →</Text>
        <Text style={styles.claimsSub}>
          Abre solicitudes, revisa el historial de estados y reenvía casos observados.
        </Text>
      </Pressable>

      <Pressable style={styles.claimsCard} onPress={() => setView("payments")}>
        <Text style={styles.claimsTitle}>Pagos de Prima y Recibos PDF →</Text>
        <Text style={styles.claimsSub}>
          Paga tu prima mensual con Idempotency-Key y consulta comprobantes.
        </Text>
      </Pressable>

      {canViewBackoffice && overview ? (
        <View style={styles.card}>
          <Text style={styles.cardTitle}>Panel RBAC Backoffice</Text>
          <Text style={styles.row}>Afiliados registrados: {overview.totalAffiliates}</Text>
          <Text style={styles.row}>Usuarios activos: {overview.activeUsers}</Text>
          <Text style={styles.row}>Pólizas totales: {overview.totalPolicies}</Text>
          <Text style={styles.row}>Dependientes activos: {overview.activeDependents}</Text>
          <Text style={styles.row}>Eventos de auditoría (24h): {overview.recentAuditEvents}</Text>
        </View>
      ) : null}

      <Pressable style={styles.logoutButton} onPress={logout}>
        <Text style={styles.logoutText}>Cerrar sesión segura</Text>
      </Pressable>
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  container: { flexGrow: 1, padding: 24, paddingTop: 64, backgroundColor: colors.background },
  header: { flexDirection: "row", justifyContent: "space-between", alignItems: "center", marginBottom: 20 },
  greeting: { fontSize: 20, fontWeight: "800", color: colors.text, flex: 1, marginRight: 8 },
  badge: { paddingHorizontal: 12, paddingVertical: 6, borderRadius: 20 },
  badgeText: { fontSize: 11, fontWeight: "800", color: colors.primaryDark },
  card: { backgroundColor: colors.surface, borderRadius: 14, padding: 18, borderWidth: 1, borderColor: colors.border, marginBottom: 14 },
  actionCard: { backgroundColor: colors.primary, borderRadius: 14, padding: 18, marginBottom: 14 },
  actionTitle: { fontSize: 16, fontWeight: "800", color: "#FFFFFF", marginBottom: 4 },
  actionSub: { fontSize: 13, color: "#D6ECEF" },
  claimsCard: { backgroundColor: colors.surface, borderRadius: 14, padding: 18, borderWidth: 1.5, borderColor: colors.primary, marginBottom: 14 },
  claimsTitle: { fontSize: 16, fontWeight: "800", color: colors.primary, marginBottom: 4 },
  claimsSub: { fontSize: 13, color: colors.textMuted },
  cardTitle: { fontSize: 15, fontWeight: "700", color: colors.primary, marginBottom: 8 },
  row: { fontSize: 14, color: colors.text, marginBottom: 4 },
  roadmap: { fontSize: 13, color: colors.textMuted, marginBottom: 6 },
  logoutButton: { borderWidth: 1, borderColor: colors.danger, borderRadius: 10, padding: 14, alignItems: "center", marginTop: 10 },
  logoutText: { color: colors.danger, fontSize: 14, fontWeight: "700" },
});
