import type { SvgIconComponent } from "@mui/icons-material";
import BuildIcon from "@mui/icons-material/BuildOutlined";
import ComputerIcon from "@mui/icons-material/ComputerOutlined";
import AppsIcon from "@mui/icons-material/AppsOutlined";
import KeyIcon from "@mui/icons-material/KeyOutlined";
import DevicesIcon from "@mui/icons-material/DevicesOutlined";
import PrintIcon from "@mui/icons-material/PrintOutlined";
import BadgeIcon from "@mui/icons-material/BadgeOutlined";
import FlightIcon from "@mui/icons-material/FlightOutlined";
import PaymentsIcon from "@mui/icons-material/PaymentsOutlined";
import CartIcon from "@mui/icons-material/ShoppingCartOutlined";
import ShippingIcon from "@mui/icons-material/LocalShippingOutlined";
import RoomIcon from "@mui/icons-material/MeetingRoomOutlined";
import SchoolIcon from "@mui/icons-material/SchoolOutlined";
import SecurityIcon from "@mui/icons-material/SecurityOutlined";
import GroupsIcon from "@mui/icons-material/GroupsOutlined";
import CodeIcon from "@mui/icons-material/CodeOutlined";
import EventIcon from "@mui/icons-material/EventOutlined";
import HelpIcon from "@mui/icons-material/HelpOutlined";

export const TYPE_ICONS: Record<string, { label: string; Icon: SvgIconComponent }> = {
  build: { label: "Arıza", Icon: BuildIcon }, computer: { label: "Bilgisayar", Icon: ComputerIcon }, apps: { label: "Yazılım", Icon: AppsIcon },
  key: { label: "Erişim", Icon: KeyIcon }, devices: { label: "Cihazlar", Icon: DevicesIcon }, print: { label: "Yazıcı", Icon: PrintIcon },
  badge: { label: "Kimlik kartı", Icon: BadgeIcon }, flight: { label: "Seyahat", Icon: FlightIcon }, payments: { label: "Ödeme", Icon: PaymentsIcon },
  cart: { label: "Satın alma", Icon: CartIcon }, shipping: { label: "Kargo", Icon: ShippingIcon }, room: { label: "Toplantı odası", Icon: RoomIcon },
  school: { label: "Eğitim", Icon: SchoolIcon }, security: { label: "Güvenlik", Icon: SecurityIcon }, groups: { label: "Ekip", Icon: GroupsIcon },
  code: { label: "Geliştirme", Icon: CodeIcon }, event: { label: "Etkinlik", Icon: EventIcon }, help: { label: "Diğer", Icon: HelpIcon },
};

export function TypeIcon({ name, size = 22 }: { name?: string | null; size?: number }) {
  const { Icon } = TYPE_ICONS[name ?? ""] ?? TYPE_ICONS.help;
  return <Icon sx={{ fontSize: size }} aria-hidden />;
}
