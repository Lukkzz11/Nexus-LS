import React from "react";
import {
  LayoutDashboard,
  KeyRound,
  Users,
  Monitor,
  History,
  Terminal,
  Shield,
  LogOut,
  X,
  SearchCheck,
} from "lucide-react";
import { useAuth } from "../../contexts/AuthContext";

export type TabId =
  | "dashboard"
  | "licencas"
  | "verificar"
  | "clientes"
  | "dispositivos"
  | "auditoria"
  | "simulador"
  | "configuracoes";

interface SidebarProps {
  currentTab: TabId;
  setCurrentTab: (tab: TabId) => void;
  mobileOpen?: boolean;
  onCloseMobile?: () => void;
  counts?: {
    licencasAtivas: number;
    clientes: number;
    dispositivos: number;
    vencendo: number;
  };
}

export const Sidebar: React.FC<SidebarProps> = ({
  currentTab,
  setCurrentTab,
  mobileOpen = false,
  onCloseMobile,
  counts,
}) => {
  const { user, logout, isSuperAdmin } = useAuth();

  const menuItems: Array<{
    id: TabId;
    label: string;
    icon: React.ComponentType<{ className?: string }>;
    badge?: number;
    badgeColor?: string;
  }> = [
    {
      id: "dashboard",
      label: "Painel Principal",
      icon: LayoutDashboard,
    },
    {
      id: "licencas",
      label: "Licenças",
      icon: KeyRound,
      badge: counts?.vencendo ? counts.vencendo : counts?.licencasAtivas,
      badgeColor: counts?.vencendo ? "bg-amber-500/20 text-amber-300" : "bg-white/10 text-slate-300",
    },
    {
      id: "verificar",
      label: "Verificar Chave",
      icon: SearchCheck,
    },
    {
      id: "clientes",
      label: "Clientes & Lojas",
      icon: Users,
      badge: counts?.clientes,
    },
    {
      id: "dispositivos",
      label: "Dispositivos",
      icon: Monitor,
      badge: counts?.dispositivos,
    },
    {
      id: "auditoria",
      label: "Histórico & Auditoria",
      icon: History,
    },
    {
      id: "simulador",
      label: "Teste Atualizador",
      icon: Terminal,
    },
    {
      id: "configuracoes",
      label: "Configurações",
      icon: Shield,
    },
  ];

  const handleSelect = (id: TabId) => {
    setCurrentTab(id);
    onCloseMobile?.();
  };

  const sidebarContent = (
    <div className="w-64 h-full bg-nexus-rail border-r border-nexus-rail-borda flex flex-col justify-between select-none">
      {/* Marca */}
      <div>
        <div className="h-[72px] px-5 flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-gradient-to-br from-blue-900 to-blue-600 flex items-center justify-center shadow-lg shadow-blue-900/40 ring-1 ring-white/10">
              <img src="./emblema-branco.png" alt="" className="w-6 h-6 object-contain" draggable={false} />
            </div>
            <div>
              <h1 className="text-[17px] font-extrabold tracking-tight text-white leading-none">
                NEXUS
              </h1>
              <p className="text-[10px] font-bold text-blue-400 uppercase tracking-wider mt-1">
                License Manager
              </p>
            </div>
          </div>

          {onCloseMobile && (
            <button
              onClick={onCloseMobile}
              className="md:hidden p-1.5 text-slate-400 hover:text-white hover:bg-white/10 rounded-lg"
            >
              <X className="w-5 h-5" />
            </button>
          )}
        </div>

        <p className="px-6 pt-2 pb-2 text-[10.5px] font-bold uppercase tracking-wider text-slate-500">
          Administração
        </p>

        {/* Itens do menu */}
        <nav className="px-3 space-y-1">
          {menuItems.map((item) => {
            const Icon = item.icon;
            const active = currentTab === item.id;
            return (
              <button
                key={item.id}
                onClick={() => handleSelect(item.id)}
                className={`group relative w-full flex items-center justify-between px-3 py-2.5 rounded-lg text-[13px] font-semibold transition duration-150 ${
                  active
                    ? "bg-blue-600/25 text-white"
                    : "text-slate-400 hover:bg-white/[0.08] hover:text-white"
                }`}
              >
                {active && (
                  <span className="absolute left-0 top-2 bottom-2 w-[3px] rounded-full bg-blue-500" />
                )}
                <div className="flex items-center gap-3">
                  <Icon
                    className={`w-4 h-4 ${
                      active ? "text-blue-400" : "text-slate-500 group-hover:text-slate-300"
                    }`}
                  />
                  <span>{item.label}</span>
                </div>
                {item.badge !== undefined && item.badge > 0 && (
                  <span
                    className={`text-[11px] font-bold px-2 py-0.5 rounded-full ${
                      item.badgeColor || "bg-white/10 text-slate-300"
                    }`}
                  >
                    {item.badge}
                  </span>
                )}
              </button>
            );
          })}
        </nav>
      </div>

      {/* Operador e sair */}
      <div className="p-3 border-t border-nexus-rail-borda">
        <div className="px-3 py-2.5 rounded-lg bg-white/[0.05] mb-2">
          <div className="flex items-center justify-between">
            <span className="text-[10px] uppercase font-bold tracking-wider text-slate-500">
              Operador
            </span>
            <span className="inline-flex items-center gap-1 text-[10px] font-semibold text-emerald-400 bg-emerald-500/15 px-1.5 py-0.5 rounded">
              <span className="w-1.5 h-1.5 rounded-full bg-emerald-400" />
              {isSuperAdmin ? "Superadmin" : "Admin"}
            </span>
          </div>
          <p className="text-xs font-semibold text-slate-200 truncate mt-1" title={user?.email || ""}>
            {user?.email || "Administrador"}
          </p>
        </div>

        <button
          onClick={logout}
          className="w-full flex items-center justify-center gap-2 px-3 py-2 text-xs font-semibold text-slate-400 hover:text-red-300 hover:bg-red-500/20 rounded-lg transition"
        >
          <LogOut className="w-3.5 h-3.5" />
          <span>Encerrar Sessão</span>
        </button>
      </div>
    </div>
  );

  return (
    <>
      {/* Desktop Sidebar */}
      <aside className="hidden md:flex shrink-0">{sidebarContent}</aside>

      {/* Mobile Drawer Overlay */}
      {mobileOpen && (
        <div className="fixed inset-0 z-50 md:hidden flex">
          <div
            className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs"
            onClick={onCloseMobile}
          />
          <div className="relative z-10 h-full">{sidebarContent}</div>
        </div>
      )}
    </>
  );
};
