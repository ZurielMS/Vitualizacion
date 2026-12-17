import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Camera,
  Cloud,
  Cpu,
  HardDrive,
  History,
  Play,
  Plus,
  RefreshCw,
  RotateCw,
  Server,
  SlidersHorizontal,
  Square,
  Trash2,
} from 'lucide-react';
import { virtualizationService } from '../../services/virtualizationService';
import { useAuth } from '../../store/AuthContext';
import type { HyperVConnectionCreatedDto, VirtualMachineListItemDto } from '../../types/api';
import {
  AlertCard,
  ConfirmDialog,
  DashboardCard,
  FilterPanel,
  KpiCard,
  LoadingState,
  PageHeader,
  PasswordInput,
  ResponsiveDataGrid,
  ResponsiveModal,
  ResponsiveTable,
  SearchBar,
  StatusBadge,
  Tabs,
} from '../../components/common';

const POWER_LABEL = ['Desconocido', 'Encendida', 'Apagada', 'Pausada', 'Suspendida', 'Desasignada'];
const OP_STATUS = ['Pendiente Aprobación', 'En Cola', 'Ejecutando', 'Completada', 'Fallida', 'Timeout', 'Cancelada', 'Rechazada'];

export function VirtualizationsPage() {
  const { hasPermission } = useAuth();
  const canCreateInfra = hasPermission('infrastructure.create');
  const canCreateVm = hasPermission('virtualmachines.create');
  const canStart = hasPermission('virtualmachines.start');
  const canStop = hasPermission('virtualmachines.stop');
  const canRestart = hasPermission('virtualmachines.restart');
  const canResize = hasPermission('virtualmachines.resize');
  const canSnap = hasPermission('virtualmachines.snapshot');
  const canDelete = hasPermission('virtualmachines.delete');

  const qc = useQueryClient();
  const [tab, setTab] = useState<'vms' | 'connections' | 'storage' | 'history'>('vms');
  const [providerFilter, setProviderFilter] = useState('');
  const [search, setSearch] = useState('');
  const [feedback, setFeedback] = useState<{ tone: 'success' | 'critical' | 'info'; msg: string } | null>(null);

  // Azure Connection Modal
  const [azureModal, setAzureModal] = useState(false);
  const [azName, setAzName] = useState('');
  const [azTenant, setAzTenant] = useState('');
  const [azClient, setAzClient] = useState('');
  const [azSecret, setAzSecret] = useState('');
  const [azSub, setAzSub] = useState('');
  const [azRegion, setAzRegion] = useState('East US');

  // AWS EC2 Connection Modal
  const [awsModal, setAwsModal] = useState(false);
  const [awsName, setAwsName] = useState('');
  const [awsKey, setAwsKey] = useState('');
  const [awsSecret, setAwsSecret] = useState('');
  const [awsRegion, setAwsRegion] = useState('us-east-1');

  // Hyper-V / KVM Gateway Modal
  const [hvModal, setHvModal] = useState(false);
  const [gwType, setGwType] = useState<'hyperv' | 'kvm'>('hyperv');
  const [hvName, setHvName] = useState('');
  const [hvLocation, setHvLocation] = useState('Datacenter On-Premise');
  const [hvCreated, setHvCreated] = useState<HyperVConnectionCreatedDto | null>(null);

  // VMware / Proxmox Modal
  const [hvApiModal, setHvApiModal] = useState<'vmware' | 'proxmox' | null>(null);
  const [apiName, setApiName] = useState('');
  const [apiEndpoint, setApiEndpoint] = useState('');
  const [apiUser, setApiUser] = useState('');
  const [apiSecret, setApiSecret] = useState('');
  const [apiIgnoreTls, setApiIgnoreTls] = useState(false);

  // Create Hyper-V VM Modal
  const [createVmModal, setCreateVmModal] = useState(false);
  const [newVmConnId, setNewVmConnId] = useState('');
  const [newVmName, setNewVmName] = useState('');
  const [newVmCpu, setNewVmCpu] = useState(2);
  const [newVmRam, setNewVmRam] = useState(4096);
  const [newVmDisk, setNewVmDisk] = useState(60);

  // Resize / Snapshot / Delete VM
  const [resizeVm, setResizeVm] = useState<VirtualMachineListItemDto | null>(null);
  const [resizeCpu, setResizeCpu] = useState(2);
  const [resizeRam, setResizeRam] = useState(4096);
  const [snapVm, setSnapVm] = useState<VirtualMachineListItemDto | null>(null);
  const [snapName, setSnapName] = useState('');
  const [deletingVm, setDeletingVm] = useState<VirtualMachineListItemDto | null>(null);

  const connsQuery = useQuery({ queryKey: ['virt', 'conns'], queryFn: virtualizationService.getConnections });
  const vmsQuery = useQuery({
    queryKey: ['virt', 'vms', providerFilter, search],
    queryFn: () => virtualizationService.getVms({ provider: providerFilter || undefined, search: search || undefined }),
  });
  const storageQuery = useQuery({ queryKey: ['virt', 'storage'], queryFn: virtualizationService.getStorage });
  const historyQuery = useQuery({ queryKey: ['virt', 'history'], queryFn: virtualizationService.getHistory });

  const azureMut = useMutation({
    mutationFn: () =>
      virtualizationService.createAzureConnection({
        name: azName,
        tenantId: azTenant,
        clientId: azClient,
        clientSecret: azSecret,
        subscriptionId: azSub,
        regionOrLabel: azRegion,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['virt', 'conns'] });
      setAzureModal(false);
      setAzName('');
      setAzSecret('');
      setFeedback({ tone: 'success', msg: 'Conexión Azure ARM cifrada y registrada. Prueba y sincroniza para descubrir VMs.' });
    },
  });

  const awsMut = useMutation({
    mutationFn: () =>
      virtualizationService.createAwsConnection({
        name: awsName,
        accessKeyId: awsKey,
        secretAccessKey: awsSecret,
        region: awsRegion,
      }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['virt', 'conns'] });
      setAwsModal(false);
      setAwsName('');
      setAwsKey('');
      setAwsSecret('');
      setFeedback({ tone: 'success', msg: 'Conexión AWS EC2 cifrada y registrada. Prueba y sincroniza para descubrir instancias.' });
    },
  });

  const hvMut = useMutation({
    mutationFn: () =>
      gwType === 'hyperv'
        ? virtualizationService.createHyperVConnection({ name: hvName, datacenterOrLocation: hvLocation })
        : virtualizationService.createKvmConnection({ name: hvName, datacenterOrLocation: hvLocation }),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['virt', 'conns'] });
      setHvCreated(res);
    },
  });

  const apiConnMut = useMutation({
    mutationFn: () =>
      hvApiModal === 'vmware'
        ? virtualizationService.createVMwareConnection({
            name: apiName,
            endpoint: apiEndpoint,
            username: apiUser,
            password: apiSecret,
            ignoreTlsErrors: apiIgnoreTls,
          })
        : virtualizationService.createProxmoxConnection({
            name: apiName,
            endpoint: apiEndpoint,
            apiTokenId: apiUser,
            apiTokenSecret: apiSecret,
            ignoreTlsErrors: apiIgnoreTls,
          }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['virt', 'conns'] });
      setHvApiModal(null);
      setApiName('');
      setApiEndpoint('');
      setApiUser('');
      setApiSecret('');
      setFeedback({ tone: 'success', msg: 'Hipervisor registrado con credenciales cifradas. Prueba y sincroniza para descubrir VMs.' });
    },
  });

  const testMut = useMutation({
    mutationFn: virtualizationService.testConnection,
    onSuccess: (res) => setFeedback({ tone: res.success ? 'success' : 'critical', msg: res.message }),
  });

  const syncMut = useMutation({
    mutationFn: virtualizationService.syncConnection,
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ['virt'] });
      setFeedback({ tone: 'success', msg: `Sincronización completada: ${res.hosts} hosts y ${res.vms} VMs descubiertas.` });
    },
    onError: (err: unknown) => {
      const e = err as { response?: { data?: { message?: string } } };
      setFeedback({ tone: 'critical', msg: e.response?.data?.message || 'Error al sincronizar proveedor.' });
    },
  });

  const vmActionMut = useMutation({
    mutationFn: ({ id, action }: { id: string; action: 'start' | 'stop' | 'restart' }) =>
      virtualizationService.vmAction(id, action),
    onSuccess: (op) => {
      void qc.invalidateQueries({ queryKey: ['virt'] });
      setFeedback({ tone: op.status === 4 ? 'critical' : 'info', msg: op.resultMessage || `Operación ${op.operationType} registrada.` });
    },
  });

  const resizeMut = useMutation({
    mutationFn: () => virtualizationService.resizeVm(resizeVm!.id, { cpuCores: resizeCpu, memoryMb: resizeRam }),
    onSuccess: (op) => {
      void qc.invalidateQueries({ queryKey: ['virt'] });
      setResizeVm(null);
      setFeedback({ tone: 'info', msg: op.resultMessage || 'Redimensionamiento procesado.' });
    },
  });

  const snapMut = useMutation({
    mutationFn: () => virtualizationService.createSnapshot(snapVm!.id, snapName),
    onSuccess: (op) => {
      void qc.invalidateQueries({ queryKey: ['virt'] });
      setSnapVm(null);
      setSnapName('');
      setFeedback({ tone: 'info', msg: op.resultMessage || 'Checkpoint encolado.' });
    },
  });

  const deleteVmMut = useMutation({
    mutationFn: virtualizationService.deleteVm,
    onSuccess: (op) => {
      void qc.invalidateQueries({ queryKey: ['virt'] });
      setDeletingVm(null);
      setFeedback({ tone: 'info', msg: op.resultMessage || 'Eliminación procesada.' });
    },
  });

  const createVmMut = useMutation({
    mutationFn: () =>
      virtualizationService.createHyperVVm({
        connectionId: newVmConnId,
        name: newVmName,
        cpuCores: newVmCpu,
        memoryMb: newVmRam,
        diskSizeGb: newVmDisk,
      }),
    onSuccess: (op) => {
      void qc.invalidateQueries({ queryKey: ['virt', 'history'] });
      setCreateVmModal(false);
      setFeedback({ tone: 'info', msg: op.resultMessage || 'Creación de VM encolada para Hyper-V Gateway.' });
    },
  });

  const hvConnections = (connsQuery.data || []).filter((c) => c.providerCode === 'hyperv');
  const vms = vmsQuery.data || [];
  const runningVms = vms.filter((v) => v.powerState === 1).length;

  return (
    <div className="space-y-6">
      <PageHeader
        title="Virtualizaciones e Hipervisores"
        description="Conectores reales IInfrastructureProvider para Microsoft Azure (ARM), AWS EC2, Hyper-V Gateway, VMware, Proxmox y KVM"
        badges={<StatusBadge label={`${connsQuery.data?.length || 0} conexiones`} tone="info" />}
        actions={
          <>
            {canCreateInfra && (
              <>
                <button type="button" onClick={() => setAzureModal(true)} className="ic-btn-primary">
                  <Cloud className="h-3.5 w-3.5" />
                  Conectar Azure
                </button>
                <button type="button" onClick={() => setAwsModal(true)} className="ic-btn-secondary">
                  <Cloud className="h-3.5 w-3.5 text-amber-400" />
                  AWS EC2
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setGwType('hyperv');
                    setHvCreated(null);
                    setHvModal(true);
                  }}
                  className="ic-btn-secondary"
                >
                  <Server className="h-3.5 w-3.5 text-[#60A5FA]" />
                  Hyper-V
                </button>
                <button type="button" onClick={() => setHvApiModal('vmware')} className="ic-btn-secondary">
                  <Cpu className="h-3.5 w-3.5 text-[#60A5FA]" />
                  VMware
                </button>
                <button type="button" onClick={() => setHvApiModal('proxmox')} className="ic-btn-secondary">
                  <Cpu className="h-3.5 w-3.5 text-[#60A5FA]" />
                  Proxmox
                </button>
                <button
                  type="button"
                  onClick={() => {
                    setGwType('kvm');
                    setHvCreated(null);
                    setHvModal(true);
                  }}
                  className="ic-btn-secondary"
                >
                  <Server className="h-3.5 w-3.5 text-[#60A5FA]" />
                  KVM/QEMU
                </button>
              </>
            )}
            {canCreateVm && hvConnections.length > 0 && (
              <button
                type="button"
                onClick={() => {
                  setNewVmConnId(hvConnections[0].id);
                  setCreateVmModal(true);
                }}
                className="inline-flex min-h-[38px] items-center gap-1.5 rounded-lg bg-emerald-600 px-3.5 py-2 text-xs font-semibold text-white hover:bg-emerald-500"
              >
                <Plus className="h-4 w-4" />
                Crear VM Hyper-V
              </button>
            )}
          </>
        }
      />

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <KpiCard title="Hipervisores" value={connsQuery.data?.length || 0} hint="Conectores registrados" icon={<Cloud className="h-4 w-4" />} tone="info" />
        <KpiCard title="Máquinas Virtuales" value={vms.length} hint="Inventario descubierto" icon={<Cpu className="h-4 w-4" />} tone="neutral" />
        <KpiCard title="Encendidas" value={runningVms} hint="En estado Running" icon={<Play className="h-4 w-4" />} tone="success" />
        <KpiCard title="Apagadas / Pausadas" value={vms.length - runningVms} hint="Sin carga activa" icon={<Square className="h-4 w-4" />} tone="warning" />
      </div>

      {feedback && <AlertCard title="Operación de virtualización" message={feedback.msg} severity={feedback.tone === 'critical' ? 'critical' : feedback.tone === 'success' ? 'success' : 'info'} />}

      <Tabs
        activeKey={tab}
        onChange={setTab}
        items={[
          { key: 'vms', label: `Máquinas Virtuales (${vms.length})`, icon: <Cpu className="h-4 w-4" /> },
          { key: 'connections', label: `Conexiones (${connsQuery.data?.length || 0})`, icon: <Cloud className="h-4 w-4" /> },
          { key: 'storage', label: 'Discos Virtuales', icon: <HardDrive className="h-4 w-4" /> },
          { key: 'history', label: 'Historial', icon: <History className="h-4 w-4" /> },
        ]}
      />

      {tab === 'vms' && (
        <div className="space-y-4">
          <FilterPanel
            onReset={() => {
              setProviderFilter('');
              setSearch('');
              void vmsQuery.refetch();
            }}
          >
            <SearchBar value={search} onChange={setSearch} placeholder="Buscar máquina virtual o host..." />
            <select value={providerFilter} onChange={(e) => setProviderFilter(e.target.value)} className="ic-select">
              <option value="">Todos los proveedores</option>
              <option value="azure">Microsoft Azure</option>
              <option value="aws">Amazon Web Services (EC2)</option>
              <option value="hyperv">Microsoft Hyper-V</option>
              <option value="vmware">VMware vSphere</option>
              <option value="proxmox">Proxmox VE</option>
              <option value="kvm">KVM / QEMU</option>
            </select>
          </FilterPanel>

          {vmsQuery.isLoading ? (
            <LoadingState />
          ) : (
            <DashboardCard title="Inventario de Máquinas Virtuales" subtitle="Ciclo de vida controlado por RBAC">
              <ResponsiveTable
                data={vmsQuery.data || []}
                keyExtractor={(v) => v.id}
                emptyTitle="Sin máquinas virtuales descubiertas"
                emptyDescription="Conecta una suscripción Azure o ejecuta el Hyper-V Windows Gateway para descubrir VMs."
                columns={[
                  {
                    key: 'name',
                    header: 'Máquina Virtual',
                    render: (v) => (
                      <div>
                        <p className="font-semibold text-[var(--ic-text)]">{v.name}</p>
                        <p className="text-[11px] text-[var(--ic-muted)]">{v.hostname} {v.resourceGroup ? `· RG ${v.resourceGroup}` : ''}</p>
                      </div>
                    ),
                  },
                  { key: 'prov', header: 'Proveedor', render: (v) => <StatusBadge label={v.providerCode.toUpperCase()} tone="info" /> },
                  { key: 'hw', header: 'vCPU / RAM', render: (v) => <span className="text-xs">{v.cpuCores} vCPU · {(v.memoryMb / 1024).toFixed(1)} GB</span> },
                  {
                    key: 'state',
                    header: 'Estado',
                    render: (v) => <StatusBadge label={POWER_LABEL[v.powerState]} tone={v.powerState === 1 ? 'success' : 'neutral'} />,
                  },
                  {
                    key: 'actions',
                    header: 'Operaciones',
                    render: (v) => (
                      <div className="flex flex-wrap gap-1">
                        {canStart && (
                          <button type="button" title="Encender" onClick={() => vmActionMut.mutate({ id: v.id, action: 'start' })} className="rounded border border-emerald-500/40 p-1.5 text-emerald-600 hover:bg-emerald-50 dark:hover:bg-emerald-950/30">
                            <Play className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canStop && (
                          <button type="button" title="Apagar" onClick={() => vmActionMut.mutate({ id: v.id, action: 'stop' })} className="rounded border border-amber-500/40 p-1.5 text-amber-600 hover:bg-amber-50 dark:hover:bg-amber-950/30">
                            <Square className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canRestart && (
                          <button type="button" title="Reiniciar" onClick={() => vmActionMut.mutate({ id: v.id, action: 'restart' })} className="rounded border border-sky-500/40 p-1.5 text-sky-600 hover:bg-sky-50 dark:hover:bg-sky-950/30">
                            <RotateCw className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canResize && (
                          <button type="button" title="Modificar CPU/RAM" onClick={() => { setResizeVm(v); setResizeCpu(v.cpuCores); setResizeRam(v.memoryMb); }} className="rounded border border-[var(--ic-border)] text-[var(--ic-text)]">
                            <SlidersHorizontal className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canSnap && v.providerCode === 'hyperv' && (
                          <button type="button" title="Crear Checkpoint" onClick={() => { setSnapVm(v); setSnapName(`Checkpoint-${new Date().toISOString().slice(0, 16)}`); }} className="rounded border border-[var(--ic-border)] text-[var(--ic-text)]">
                            <Camera className="h-3.5 w-3.5" />
                          </button>
                        )}
                        {canDelete && (
                          <button type="button" title="Eliminar VM" onClick={() => setDeletingVm(v)} className="rounded border border-rose-500/40 p-1.5 text-rose-600">
                            <Trash2 className="h-3.5 w-3.5" />
                          </button>
                        )}
                      </div>
                    ),
                  },
                ]}
              />
            </DashboardCard>
          )}
        </div>
      )}

      {tab === 'connections' && (
        <ResponsiveDataGrid
          items={connsQuery.data || []}
          keyExtractor={(c) => c.id}
          emptyTitle="Sin hipervisores o nubes conectadas"
          emptyDescription="Registra una suscripción Azure o un Hyper-V Windows Gateway."
          renderItem={(c) => (
            <DashboardCard
              title={c.name}
              subtitle={`${c.providerName} · ${c.regionOrDatacenter || c.endpoint}`}
              actions={<StatusBadge label={c.lastError ? 'Error' : c.lastSyncAtUtc ? 'Sincronizado' : 'Pendiente'} tone={c.lastError ? 'danger' : c.lastSyncAtUtc ? 'success' : 'warning'} />}
            >
              <div className="space-y-3 text-xs">
                <p className="text-[var(--ic-muted)]">Hosts: <strong>{c.discoveredHostsCount}</strong> · VMs: <strong>{c.discoveredVmsCount}</strong></p>
                {c.lastError && <p className="text-rose-500">{c.lastError}</p>}
                <div className="flex flex-wrap gap-2">
                  <button type="button" onClick={() => testMut.mutate(c.id)} className="ic-btn-secondary min-h-[34px] px-3 py-1 text-xs">
                    Probar conexión
                  </button>
                  {(c.providerCode === 'azure' || c.providerCode === 'aws' || c.providerCode === 'vmware' || c.providerCode === 'proxmox') && (
                    <button type="button" onClick={() => syncMut.mutate(c.id)} className="ic-btn-primary min-h-[34px] px-3 py-1 text-xs">
                      <RefreshCw className="h-3.5 w-3.5" />
                      Sincronizar
                    </button>
                  )}
                </div>
              </div>
            </DashboardCard>
          )}
        />
      )}

      {tab === 'storage' && (
        <DashboardCard title="Discos Virtuales y VHD/VHDX" subtitle="Inventario consolidado de Azure Managed Disks y Hyper-V">
          <ResponsiveTable
            data={storageQuery.data || []}
            keyExtractor={(d) => d.id}
            emptyTitle="Sin discos virtuales descubiertos"
            columns={[
              { key: 'name', header: 'Disco', render: (d) => <span className="font-semibold">{d.name}</span> },
              { key: 'type', header: 'Tipo / Formato', render: (d) => `${d.diskType} (${d.fileSystem || '—'})` },
              { key: 'host', header: 'Host / Ubicación', render: (d) => d.hostname || d.mountPoint || '—' },
              { key: 'size', header: 'Capacidad', render: (d) => `${(d.capacityBytes / 1073741824).toFixed(1)} GB` },
            ]}
          />
        </DashboardCard>
      )}

      {tab === 'history' && (
        <DashboardCard title="Historial de Operaciones de Virtualización">
          <ResponsiveTable
            data={historyQuery.data || []}
            keyExtractor={(o) => o.id}
            emptyTitle="Sin operaciones registradas"
            columns={[
              { key: 'op', header: 'Acción', render: (o) => <code className="text-xs font-semibold">{o.operationType}</code> },
              { key: 'st', header: 'Estado', render: (o) => <StatusBadge label={OP_STATUS[o.status]} tone={o.status === 3 ? 'success' : o.status === 4 ? 'danger' : 'info'} /> },
              { key: 'msg', header: 'Resultado', render: (o) => <span className="text-xs">{o.resultMessage || '—'}</span> },
              { key: 'dt', header: 'Fecha UTC', render: (o) => <span className="font-mono text-xs">{new Date(o.createdAtUtc).toISOString().slice(0, 19)}</span> },
            ]}
          />
        </DashboardCard>
      )}

      {/* Modal AWS EC2 */}
      <ResponsiveModal open={awsModal} title="Conectar Amazon Web Services (EC2)" subtitle="Autenticación AWS SigV4 cifrada con AES-256-GCM" onClose={() => setAwsModal(false)} maxWidth="max-w-md">
        <div className="space-y-3">
          <input value={awsName} onChange={(e) => setAwsName(e.target.value)} placeholder="Nombre de conexión (ej. AWS Producción)" className="ic-input" />
          <input value={awsKey} onChange={(e) => setAwsKey(e.target.value)} placeholder="AWS Access Key ID (AKIA...)" className="ic-input font-mono text-xs" />
          <PasswordInput value={awsSecret} onChange={(e) => setAwsSecret(e.target.value)} placeholder="AWS Secret Access Key" />
          <input value={awsRegion} onChange={(e) => setAwsRegion(e.target.value)} placeholder="Región (ej. us-east-1, us-west-2, eu-west-1)" className="ic-input font-mono text-xs" />
          <button type="button" onClick={() => awsMut.mutate()} disabled={!awsName || !awsKey || !awsSecret || !awsRegion} className="ic-btn-primary w-full">
            Guardar conexión AWS EC2
          </button>
        </div>
      </ResponsiveModal>

      {/* Modal Azure */}
      <ResponsiveModal open={azureModal} title="Conectar Microsoft Azure (ARM + Entra ID)" onClose={() => setAzureModal(false)} maxWidth="max-w-lg">
        <div className="space-y-3">
          <input value={azName} onChange={(e) => setAzName(e.target.value)} placeholder="Nombre de conexión (ej. Azure Producción)" className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <input value={azTenant} onChange={(e) => setAzTenant(e.target.value)} placeholder="Tenant ID (Directory ID)" className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <input value={azClient} onChange={(e) => setAzClient(e.target.value)} placeholder="Client ID (Application ID)" className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <PasswordInput value={azSecret} onChange={(e) => setAzSecret(e.target.value)} placeholder="Client Secret (cifrado con AES-256-GCM)" />
          <input value={azSub} onChange={(e) => setAzSub(e.target.value)} placeholder="Subscription ID" className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <input value={azRegion} onChange={(e) => setAzRegion(e.target.value)} placeholder="Región / Etiqueta" className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <button type="button" onClick={() => azureMut.mutate()} disabled={!azName || !azTenant || !azClient || !azSecret || !azSub} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">
            Guardar conexión Azure
          </button>
        </div>
      </ResponsiveModal>

      {/* Modal Hyper-V / KVM Gateway */}
      <ResponsiveModal open={hvModal} title={`Registrar Gateway ${gwType === 'hyperv' ? 'Hyper-V' : 'KVM/QEMU'}`} subtitle="Conexión saliente segura sin exponer WinRM/SSH a Internet" onClose={() => setHvModal(false)} maxWidth="max-w-xl">
        <div className="space-y-3">
          {!hvCreated ? (
            <>
              <input value={hvName} onChange={(e) => setHvName(e.target.value)} placeholder={`Nombre del nodo/clúster ${gwType.toUpperCase()}`} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
              <input value={hvLocation} onChange={(e) => setHvLocation(e.target.value)} placeholder="Ubicación / Datacenter" className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
              <button type="button" onClick={() => hvMut.mutate()} disabled={!hvName} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">
                Generar credenciales del Gateway
              </button>
            </>
          ) : (
            <div className="space-y-3">
              <AlertCard title="Gateway registrado" message="Ejecuta este comando desde el nodo del hipervisor (conexión saliente HTTPS):" severity="success" />
              <pre className="overflow-x-auto rounded-lg bg-slate-950 p-3 font-mono text-xs text-emerald-300">{hvCreated.launchCommand}</pre>
            </div>
          )}
        </div>
      </ResponsiveModal>

      {/* Modal VMware / Proxmox */}
      <ResponsiveModal open={Boolean(hvApiModal)} title={hvApiModal === 'vmware' ? 'Conectar VMware vSphere / ESXi' : 'Conectar Proxmox VE'} onClose={() => setHvApiModal(null)} maxWidth="max-w-md">
        <div className="space-y-3">
          <input value={apiName} onChange={(e) => setApiName(e.target.value)} placeholder="Nombre de conexión" className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <input value={apiEndpoint} onChange={(e) => setApiEndpoint(e.target.value)} placeholder={hvApiModal === 'vmware' ? 'https://vcenter.dominio.local' : 'https://pve.dominio.local:8006'} className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <input value={apiUser} onChange={(e) => setApiUser(e.target.value)} placeholder={hvApiModal === 'vmware' ? 'administrator@vsphere.local' : 'API Token ID (root@pam!icc)'} className="min-h-[40px] w-full rounded-lg border px-3 font-mono text-xs border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <PasswordInput value={apiSecret} onChange={(e) => setApiSecret(e.target.value)} placeholder={hvApiModal === 'vmware' ? 'Contraseña vSphere' : 'API Token Secret'} />
          <label className="flex items-center gap-2 text-xs">
            <input type="checkbox" checked={apiIgnoreTls} onChange={(e) => setApiIgnoreTls(e.target.checked)} className="h-4 w-4 rounded" />
            Aceptar certificado TLS autofirmado (solo laboratorio/red privada)
          </label>
          <button type="button" onClick={() => apiConnMut.mutate()} disabled={!apiName || !apiEndpoint || !apiUser || !apiSecret} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">
            Guardar hipervisor cifrado
          </button>
        </div>
      </ResponsiveModal>

      {/* Modal Crear VM Hyper-V */}
      <ResponsiveModal open={createVmModal} title="Crear Máquina Virtual en Hyper-V" onClose={() => setCreateVmModal(false)} maxWidth="max-w-md">
        <div className="space-y-3">
          <input value={newVmName} onChange={(e) => setNewVmName(e.target.value)} placeholder="Nombre de VM (ej. APP-PROD-01)" className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <div className="grid grid-cols-3 gap-2">
            <div><label className="text-[11px]">vCPU</label><input type="number" value={newVmCpu} onChange={(e) => setNewVmCpu(Number(e.target.value))} className="min-h-[38px] w-full rounded-lg border px-2 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" /></div>
            <div><label className="text-[11px]">RAM MB</label><input type="number" value={newVmRam} onChange={(e) => setNewVmRam(Number(e.target.value))} className="min-h-[38px] w-full rounded-lg border px-2 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" /></div>
            <div><label className="text-[11px]">VHDX GB</label><input type="number" value={newVmDisk} onChange={(e) => setNewVmDisk(Number(e.target.value))} className="min-h-[38px] w-full rounded-lg border px-2 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" /></div>
          </div>
          <button type="button" onClick={() => createVmMut.mutate()} disabled={!newVmName} className="min-h-[42px] w-full rounded-lg bg-emerald-600 text-sm font-semibold text-white">
            Encolar creación en Hyper-V
          </button>
        </div>
      </ResponsiveModal>

      {/* Modal Resize */}
      <ResponsiveModal open={Boolean(resizeVm)} title={`Redimensionar ${resizeVm?.name || ''}`} onClose={() => setResizeVm(null)} maxWidth="max-w-sm">
        <div className="space-y-3">
          <div><label className="text-xs">vCPU</label><input type="number" value={resizeCpu} onChange={(e) => setResizeCpu(Number(e.target.value))} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" /></div>
          <div><label className="text-xs">RAM (MB)</label><input type="number" value={resizeRam} onChange={(e) => setResizeRam(Number(e.target.value))} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" /></div>
          <button type="button" onClick={() => resizeMut.mutate()} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">Aplicar cambio</button>
        </div>
      </ResponsiveModal>

      {/* Modal Checkpoint */}
      <ResponsiveModal open={Boolean(snapVm)} title={`Crear Checkpoint — ${snapVm?.name || ''}`} onClose={() => setSnapVm(null)} maxWidth="max-w-sm">
        <div className="space-y-3">
          <input value={snapName} onChange={(e) => setSnapName(e.target.value)} className="min-h-[40px] w-full rounded-lg border px-3 text-sm border-[var(--ic-border)] bg-[var(--ic-surface)] text-[var(--ic-text)]" />
          <button type="button" onClick={() => snapMut.mutate()} className="min-h-[42px] w-full rounded-lg bg-[#3B82F6] text-sm font-semibold text-white">Crear Checkpoint</button>
        </div>
      </ResponsiveModal>

      <ConfirmDialog
        open={Boolean(deletingVm)}
        title="Eliminar máquina virtual"
        message={`¿Confirmas eliminar la máquina virtual "${deletingVm?.name}"? Esta acción se ejecutará en ${deletingVm?.providerCode.toUpperCase()}.`}
        confirmLabel="Eliminar VM"
        isPending={deleteVmMut.isPending}
        onConfirm={() => deletingVm && deleteVmMut.mutate(deletingVm.id)}
        onCancel={() => setDeletingVm(null)}
      />
    </div>
  );
}
