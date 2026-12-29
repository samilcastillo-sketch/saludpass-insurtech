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
import { PaymentMethod, PaymentReceipt } from "../types/payment";
import { PolicySummary } from "../types/policy";

interface Props {
  onBack: () => void;
}

function makeIdempotencyKey(policyId: string, year: number, month: number): string {
  return `pay-${policyId.slice(0, 8)}-${year}${String(month).padStart(2, "0")}-${Date.now().toString(36)}`;
}

export function PaymentsScreen({ onBack }: Props) {
  const [policy, setPolicy] = useState<PolicySummary | null>(null);
  const [payments, setPayments] = useState<PaymentReceipt[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const now = new Date();
  const [year, setYear] = useState(String(now.getFullYear()));
  const [month, setMonth] = useState(String(now.getMonth() + 1));
  const [method, setMethod] = useState<PaymentMethod>("TARJETA");
  const [cardLast4, setCardLast4] = useState("4242");
  const [activeKey, setActiveKey] = useState<string | null>(null);

  const loadData = async () => {
    setLoading(true);
    setError(null);
    try {
      const [policies, list] = await Promise.all([
        saludPassApi.getMyPolicies(),
        saludPassApi.getMyPayments(),
      ]);
      if (policies.length > 0) setPolicy(policies[0]);
      setPayments(list);
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudieron cargar los pagos.");
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const handlePay = async () => {
    if (!policy) return;
    setError(null);
    setNotice(null);
    const y = Number(year);
    const m = Number(month);
    const idemKey = activeKey ?? makeIdempotencyKey(policy.id, y, m);
    setActiveKey(idemKey);

    try {
      const receipt = await saludPassApi.createPayment(
        {
          policyId: policy.id,
          periodYear: y,
          periodMonth: m,
          paymentMethod: method,
          cardLast4: method === "TARJETA" ? cardLast4.trim() : undefined,
        },
        idemKey
      );
      setNotice(`Pago confirmado: ${receipt.receiptNumber} (${receipt.currency} ${receipt.amountDop.toLocaleString()})`);
      setActiveKey(null);
      await loadData();
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo procesar el pago.");
    }
  };

  return (
    <ScrollView contentContainerStyle={styles.container}>
      <Pressable onPress={onBack} style={styles.backBtn}>
        <Text style={styles.backText}>← Volver</Text>
      </Pressable>

      <Text style={styles.title}>Pagos de Prima y Recibos</Text>
      {loading ? <ActivityIndicator size="large" color={colors.primary} /> : null}
      {error ? <Text style={styles.error}>{error}</Text> : null}
      {notice ? <Text style={styles.notice}>{notice}</Text> : null}

      {policy ? (
        <View style={styles.card}>
          <Text style={styles.cardTitle}>Pagar prima — {policy.planName}</Text>
          <Text style={styles.meta}>
            Monto oficial del plan: RD${policy.monthlyPremiumDop.toLocaleString()} / mes
          </Text>
          <Text style={styles.hint}>
            El monto siempre lo calcula el servidor. Protegido con Idempotency-Key.
          </Text>

          <View style={styles.rowInputs}>
            <TextInput style={[styles.input, { flex: 1 }]} keyboardType="number-pad" placeholder="Año" value={year} onChangeText={setYear} />
            <TextInput style={[styles.input, { flex: 1 }]} keyboardType="number-pad" placeholder="Mes (1-12)" value={month} onChangeText={setMonth} />
          </View>

          <View style={styles.relRow}>
            {(["TARJETA", "TRANSFERENCIA"] as const).map((m) => (
              <Pressable
                key={m}
                onPress={() => setMethod(m)}
                style={[styles.chip, method === m && styles.chipActive]}
              >
                <Text style={[styles.chipText, method === m && styles.chipTextActive]}>{m}</Text>
              </Pressable>
            ))}
          </View>

          {method === "TARJETA" ? (
            <TextInput
              style={styles.input}
              keyboardType="number-pad"
              maxLength={4}
              placeholder="Últimos 4 dígitos (PCI-safe)"
              value={cardLast4}
              onChangeText={setCardLast4}
            />
          ) : null}

          <Pressable style={styles.primaryBtn} onPress={handlePay}>
            <Text style={styles.primaryBtnText}>Confirmar pago seguro</Text>
          </Pressable>
        </View>
      ) : null}

      <Text style={styles.subHeading}>Historial de comprobantes</Text>
      {payments.map((p) => (
        <View key={p.id} style={styles.card}>
          <View style={styles.rowBetween}>
            <Text style={styles.cardTitle}>{p.receiptNumber}</Text>
            <Text style={styles.status}>{p.status}</Text>
          </View>
          <Text style={styles.meta}>
            Período: {p.periodYear}-{String(p.periodMonth).padStart(2, "0")} · {p.currency} {p.amountDop.toLocaleString()}
          </Text>
          <Text style={styles.meta}>
            {p.paymentMethod} ({p.maskedInstrument}) · Ref: {p.gatewayReference}
          </Text>
          <Text style={styles.pdfHint}>Recibo PDF: /api/v1/payments/{p.id}/receipt.pdf</Text>
        </View>
      ))}
    </ScrollView>
  );
}

const styles = StyleSheet.create({
  container: { flexGrow: 1, padding: 20, paddingTop: 56, backgroundColor: colors.background },
  backBtn: { marginBottom: 12 },
  backText: { color: colors.primary, fontWeight: "700", fontSize: 15 },
  title: { fontSize: 22, fontWeight: "800", color: colors.text, marginBottom: 14 },
  subHeading: { fontSize: 15, fontWeight: "700", color: colors.text, marginVertical: 8 },
  error: { color: colors.danger, marginBottom: 12, fontSize: 13 },
  notice: { backgroundColor: "#E6F6F0", color: "#146C4E", padding: 12, borderRadius: 10, marginBottom: 12, fontSize: 13, fontWeight: "600" },
  card: { backgroundColor: colors.surface, borderRadius: 14, padding: 16, borderWidth: 1, borderColor: colors.border, marginBottom: 12 },
  rowBetween: { flexDirection: "row", justifyContent: "space-between", alignItems: "center", marginBottom: 4 },
  rowInputs: { flexDirection: "row", gap: 10, marginTop: 10 },
  cardTitle: { fontSize: 15, fontWeight: "700", color: colors.primary },
  status: { fontSize: 10, fontWeight: "800", color: colors.accent, backgroundColor: "#E6F6F0", paddingHorizontal: 10, paddingVertical: 4, borderRadius: 12 },
  meta: { fontSize: 13, color: colors.text, marginTop: 3 },
  hint: { fontSize: 11, color: colors.textMuted, marginTop: 4 },
  pdfHint: { fontSize: 10, color: colors.primaryDark, marginTop: 6, fontFamily: "monospace" },
  relRow: { flexDirection: "row", gap: 8, marginBottom: 10 },
  chip: { borderWidth: 1, borderColor: colors.border, borderRadius: 16, paddingHorizontal: 12, paddingVertical: 6 },
  chipActive: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { fontSize: 11, fontWeight: "700", color: colors.textMuted },
  chipTextActive: { color: "#FFFFFF" },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 8, padding: 10, marginBottom: 8, backgroundColor: "#FAFDFE" },
  primaryBtn: { backgroundColor: colors.primary, borderRadius: 10, padding: 12, alignItems: "center", marginTop: 6 },
  primaryBtnText: { color: "#FFFFFF", fontWeight: "700", fontSize: 14 },
});
