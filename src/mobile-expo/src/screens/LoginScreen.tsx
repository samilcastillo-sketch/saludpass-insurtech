import React, { useState } from "react";
import {
  ActivityIndicator,
  Pressable,
  StyleSheet,
  Text,
  TextInput,
  View,
} from "react-native";
import { ApiError } from "../api/client";
import { useAuth } from "../context/AuthContext";
import { colors } from "../theme/colors";

interface Props {
  onGoToRegister: () => void;
}

export function LoginScreen({ onGoToRegister }: Props) {
  const { login } = useAuth();
  const [email, setEmail] = useState("afiliado@saludpass.do");
  const [password, setPassword] = useState("SaludPass123!");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async () => {
    setError(null);
    setSubmitting(true);
    try {
      await login({ email: email.trim(), password });
    } catch (err) {
      setError(
        err instanceof ApiError
          ? err.message
          : "No se pudo conectar con la API de SaludPass."
      );
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <View style={styles.container}>
      <Text style={styles.brand}>SaludPass</Text>
      <Text style={styles.subtitle}>
        Acceso seguro de afiliados, analistas y auditores (Fase 1)
      </Text>

      <View style={styles.card}>
        <Text style={styles.label}>Correo corporativo o personal</Text>
        <TextInput
          style={styles.input}
          autoCapitalize="none"
          keyboardType="email-address"
          value={email}
          onChangeText={setEmail}
          placeholder="usuario@saludpass.do"
        />

        <Text style={styles.label}>Contraseña</Text>
        <TextInput
          style={styles.input}
          secureTextEntry
          value={password}
          onChangeText={setPassword}
          placeholder="••••••••"
        />

        {error ? <Text style={styles.error}>{error}</Text> : null}

        <Pressable
          style={[styles.button, submitting && styles.buttonDisabled]}
          onPress={handleSubmit}
          disabled={submitting}
        >
          {submitting ? (
            <ActivityIndicator color="#FFFFFF" />
          ) : (
            <Text style={styles.buttonText}>Iniciar sesión</Text>
          )}
        </Pressable>

        <Pressable style={styles.linkButton} onPress={onGoToRegister}>
          <Text style={styles.linkText}>¿Nuevo afiliado? Crear cuenta</Text>
        </Pressable>
      </View>

      <View style={styles.demoBox}>
        <Text style={styles.demoTitle}>Cuentas demo RBAC (Development):</Text>
        <Pressable
          onPress={() => {
            setEmail("afiliado@saludpass.do");
            setPassword("SaludPass123!");
          }}
        >
          <Text style={styles.demoItem}>• AFILIADO: afiliado@saludpass.do</Text>
        </Pressable>
        <Pressable
          onPress={() => {
            setEmail("analista@saludpass.do");
            setPassword("Analista123!");
          }}
        >
          <Text style={styles.demoItem}>• ANALISTA: analista@saludpass.do</Text>
        </Pressable>
        <Pressable
          onPress={() => {
            setEmail("auditor@saludpass.do");
            setPassword("Auditor123!");
          }}
        >
          <Text style={styles.demoItem}>• AUDITOR: auditor@saludpass.do</Text>
        </Pressable>
      </View>
    </View>
  );
}

const styles = StyleSheet.create({
  container: { flex: 1, justifyContent: "center", padding: 24, backgroundColor: colors.background },
  brand: { fontSize: 32, fontWeight: "800", color: colors.primary, textAlign: "center" },
  subtitle: { fontSize: 14, color: colors.textMuted, textAlign: "center", marginTop: 6, marginBottom: 24 },
  card: { backgroundColor: colors.surface, borderRadius: 16, padding: 20, borderWidth: 1, borderColor: colors.border },
  label: { fontSize: 13, fontWeight: "600", color: colors.text, marginBottom: 6, marginTop: 10 },
  input: { borderWidth: 1, borderColor: colors.border, borderRadius: 10, padding: 12, fontSize: 15, color: colors.text, backgroundColor: "#FAFDFE" },
  error: { color: colors.danger, fontSize: 13, marginTop: 12 },
  button: { backgroundColor: colors.primary, borderRadius: 10, padding: 14, alignItems: "center", marginTop: 18 },
  buttonDisabled: { opacity: 0.65 },
  buttonText: { color: "#FFFFFF", fontSize: 15, fontWeight: "700" },
  linkButton: { alignItems: "center", marginTop: 14 },
  linkText: { color: colors.primary, fontSize: 14, fontWeight: "600" },
  demoBox: { marginTop: 20, padding: 14, borderRadius: 12, backgroundColor: "#EBF2F4" },
  demoTitle: { fontSize: 12, fontWeight: "700", color: colors.text, marginBottom: 6 },
  demoItem: { fontSize: 12, color: colors.primaryDark, paddingVertical: 3 },
});
