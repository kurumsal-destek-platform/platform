import { lazy, Suspense } from "react";
import { Navigate, Route, Routes } from "react-router-dom";
import { Box, CircularProgress } from "@mui/material";
import { RequireAuth } from "./auth";

// Her sayfa ayrı parça: ilk açılışta sadece gereken kod iner
const Layout = lazy(() => import("./components/Layout"));
const auth = () => import("./pages/AuthPages");
const LoginPage = lazy(() => import("./pages/LoginPage"));
const RegisterPage = lazy(() => auth().then((m) => ({ default: m.RegisterPage })));
const ForgotPasswordPage = lazy(() => auth().then((m) => ({ default: m.ForgotPasswordPage })));
const SetPasswordPage = lazy(() => auth().then((m) => ({ default: m.SetPasswordPage })));
const VerifyEmailPage = lazy(() => auth().then((m) => ({ default: m.VerifyEmailPage })));
const MfaSetupPage = lazy(() => import("./pages/MfaSetupPage"));
const SsoCompletePage = lazy(() => import("./pages/SsoCompletePage"));
const MsDemoPage = lazy(() => import("./pages/MsDemoPage"));
const ApprovalDecidePage = lazy(() => import("./pages/ApprovalDecidePage"));
const HomePage = lazy(() => import("./pages/HomePage"));
const ProjectsPage = lazy(() => import("./pages/ProjectsPage"));
const ProjectPage = lazy(() => import("./pages/ProjectPage"));
const TicketsPage = lazy(() => import("./pages/TicketsPage"));
const NewTicketPage = lazy(() => import("./pages/NewTicketPage"));
const ApprovalsPage = lazy(() => import("./pages/ApprovalsPage"));
const KnowledgePage = lazy(() => import("./pages/KnowledgePage"));
const AssistantPage = lazy(() => import("./pages/AssistantPage"));
const AskDataPage = lazy(() => import("./pages/AskDataPage"));
const DashboardPage = lazy(() => import("./pages/DashboardPage"));
const ReportsPage = lazy(() => import("./pages/ReportsPage"));
const PerformancePage = lazy(() => import("./pages/PerformancePage"));
const ProblemsPage = lazy(() => import("./pages/ProblemsPage"));
const IncidentsPage = lazy(() => import("./pages/IncidentsPage"));
const KnowledgeGapsPage = lazy(() => import("./pages/KnowledgeGapsPage"));
const CannedPage = lazy(() => import("./pages/CannedPage"));
const UsersPage = lazy(() => import("./pages/UsersPage"));
const RequestTypesPage = lazy(() => import("./pages/RequestTypesPage"));
const AutomationPage = lazy(() => import("./pages/AutomationPage"));
const SettingsPage = lazy(() => import("./pages/SettingsPage"));
const SystemPage = lazy(() => import("./pages/SystemPage"));
const ProfilePage = lazy(() => import("./pages/ProfilePage"));

const Loading = () => <Box sx={{ display: "grid", placeItems: "center", minHeight: "100vh" }}><CircularProgress aria-label="Yükleniyor" /></Box>;

export default function App() {
  return (
    <Suspense fallback={<Loading />}>
      <Routes>
        {/* Herkese açık sayfalar */}
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
        <Route path="/forgot-password" element={<ForgotPasswordPage />} />
        <Route path="/reset-password" element={<SetPasswordPage mode="reset" />} />
        <Route path="/accept-invite" element={<SetPasswordPage mode="invite" />} />
        <Route path="/verify-email" element={<VerifyEmailPage />} />
        <Route path="/sso/complete" element={<SsoCompletePage />} />
        <Route path="/ms-demo" element={<MsDemoPage />} />

        {/* Giriş ister ama menüsüz: tek işe odaklanan ekranlar */}
        <Route path="/mfa-setup" element={<RequireAuth><MfaSetupPage /></RequireAuth>} />
        <Route path="/approvals/decide" element={<RequireAuth><ApprovalDecidePage /></RequireAuth>} />

        <Route element={<RequireAuth><Layout /></RequireAuth>}>
          <Route path="/" element={<HomePage />} />
          <Route path="/projects" element={<ProjectsPage />} />
          <Route path="/projects/:key" element={<ProjectPage />} />
          <Route path="/tickets" element={<TicketsPage />} />
          <Route path="/tickets/new" element={<NewTicketPage />} />
          <Route path="/approvals" element={<ApprovalsPage />} />
          <Route path="/kb" element={<KnowledgePage />} />
          <Route path="/assistant" element={<AssistantPage />} />
          <Route path="/ask-data" element={<AskDataPage />} />
          <Route path="/dashboard" element={<DashboardPage />} />
          <Route path="/reports" element={<ReportsPage />} />
          <Route path="/performance" element={<PerformancePage />} />
          <Route path="/problems" element={<ProblemsPage />} />
          <Route path="/incidents" element={<IncidentsPage />} />
          <Route path="/insights/gaps" element={<KnowledgeGapsPage />} />
          <Route path="/canned" element={<CannedPage />} />
          <Route path="/users" element={<UsersPage />} />
          <Route path="/request-types" element={<RequestTypesPage />} />
          <Route path="/automation" element={<AutomationPage />} />
          <Route path="/settings" element={<SettingsPage />} />
          <Route path="/system" element={<SystemPage />} />
          <Route path="/profile" element={<ProfilePage />} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </Suspense>
  );
}
