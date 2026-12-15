// Control de Viajes, Perfiles y Permisos | Atlantic Express NY ⇄ Providence

const API_BASE = (window.location.protocol === 'file:' || (window.location.port !== '5187' && window.location.port !== '')) 
  ? 'http://localhost:5187' 
  : '';

// Estado Global
const state = {
  activeTab: 'booking',
  companyName: 'ATLANTIC EXPRESS',
  originCity: 'New York',
  destinationCity: 'Providence',
  direction: 'NY_TO_PVD',
  date: new Date().toISOString().split('T')[0],
  tripTime: '06:00 AM',
  passengerCount: 1,
  hasPackages: false,
  packagePrice: 0.00,
  passengerFare: 50.00, // Dinámico desde la BD
  schedules: ["06:00 AM", "02:00 PM", "05:00 PM"],
  currentUser: {
    username: 'superadmin',
    fullName: 'Administrador del Software (SaaS)',
    role: 'SuperAdmin',
    token: ''
  }
};

function getAuthHeaders(extra = {}) {
  const headers = { ...extra };
  if (state.currentUser && state.currentUser.token) {
    headers['Authorization'] = `Bearer ${state.currentUser.token}`;
    headers['X-Auth-Token'] = state.currentUser.token;
  }
  return headers;
}

function escapeHtml(str) {
  if (str === null || str === undefined) return '';
  return String(str)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

document.addEventListener('DOMContentLoaded', async () => {
  // Cargar usuario guardado en sesión previa si existe
  const savedUser = localStorage.getItem('atlantic_current_user');
  if (savedUser) {
    try {
      state.currentUser = JSON.parse(savedUser);
    } catch { }
  }

  // Si no tiene token firmado aún, autenticar sesión inicial por defecto
  if (!state.currentUser || !state.currentUser.token) {
    try {
      const res = await fetch(`${API_BASE}/api/auth/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ username: 'superadmin', password: 'admin123' })
      });
      if (res.ok) {
        state.currentUser = await res.json();
        localStorage.setItem('atlantic_current_user', JSON.stringify(state.currentUser));
      }
    } catch { }
  }

  setQuickDate(0);

  const driverDate = document.getElementById('driver-date');
  const opDate = document.getElementById('op-date');
  if (driverDate) driverDate.value = state.date;
  if (opDate) opDate.value = state.date;

  // Cargar configuración de empresa, ciudades, precios y horarios desde la BD
  await loadSystemConfig();

  // Aplicar restricciones según el rol activo
  applyRolePermissions();
});

// ===================================================================
// GESTIÓN DE ROLES Y PERMISOS
// ===================================================================

function applyRolePermissions() {
  const user = state.currentUser;

  // Actualizar etiqueta del header
  const nameEl = document.getElementById('current-user-name');
  const roleBadge = document.getElementById('current-user-role-badge');
  if (nameEl) nameEl.textContent = user.fullName || user.username;
  if (roleBadge) {
    roleBadge.textContent = user.role;
    if (user.role === 'SuperAdmin') {
      roleBadge.className = 'bg-rose-500/20 text-rose-300 text-[10px] font-black px-1.5 py-0.5 rounded border border-rose-400/30 ml-1';
    } else if (user.role === 'BusinessAdmin') {
      roleBadge.className = 'bg-amber-500/20 text-amber-300 text-[10px] font-black px-1.5 py-0.5 rounded border border-amber-400/30 ml-1';
    } else {
      roleBadge.className = 'bg-blue-500/20 text-blue-300 text-[10px] font-black px-1.5 py-0.5 rounded border border-blue-400/30 ml-1';
    }
  }

  // Permisos de pestañas
  const btnBooking = document.getElementById('nav-btn-booking');
  const btnOpList = document.getElementById('nav-btn-operator-list');
  const btnDriver = document.getElementById('nav-btn-driver');
  const btnBusConfig = document.getElementById('nav-btn-bus-config');
  const btnUserMgmt = document.getElementById('nav-btn-user-management');

  if (user.role === 'Operator') {
    // Operador / Despachador: agenda pasajeros, cancela reservas y despacha la Hoja de Chofer (sin teléfonos)
    if (btnBooking) btnBooking.classList.remove('hidden');
    if (btnOpList) btnOpList.classList.remove('hidden');
    if (btnDriver) btnDriver.classList.remove('hidden');
    if (btnBusConfig) btnBusConfig.classList.add('hidden');
    if (btnUserMgmt) btnUserMgmt.classList.add('hidden');

    if (state.activeTab === 'bus-config' || state.activeTab === 'user-management') {
      switchTab('booking');
    }
  } else if (user.role === 'BusinessAdmin') {
    // Admin de autobuses puede agendar, cancelar, ver hoja de chofer y configurar horarios/precios/empresa
    if (btnBooking) btnBooking.classList.remove('hidden');
    if (btnOpList) btnOpList.classList.remove('hidden');
    if (btnDriver) btnDriver.classList.remove('hidden');
    if (btnBusConfig) btnBusConfig.classList.remove('hidden');
    if (btnUserMgmt) btnUserMgmt.classList.add('hidden');

    if (state.activeTab === 'user-management') {
      switchTab('booking');
    }
  } else {
    // SuperAdmin tiene todas las funciones
    if (btnBooking) btnBooking.classList.remove('hidden');
    if (btnOpList) btnOpList.classList.remove('hidden');
    if (btnDriver) btnDriver.classList.remove('hidden');
    if (btnBusConfig) btnBusConfig.classList.remove('hidden');
    if (btnUserMgmt) btnUserMgmt.classList.remove('hidden');
  }
}

function openLoginModal() {
  document.getElementById('login-modal').classList.remove('hidden');
}

function closeLoginModal() {
  document.getElementById('login-modal').classList.add('hidden');
}

async function quickLogin(username, password) {
  try {
    const res = await fetch(`${API_BASE}/api/auth/login`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ username, password })
    });

    if (!res.ok) throw new Error('Error al iniciar sesión');

    const user = await res.json();
    state.currentUser = user;
    localStorage.setItem('atlantic_current_user', JSON.stringify(user));

    await loadSystemConfig();
    applyRolePermissions();
    closeLoginModal();
    showToast(`Conectado como: ${user.fullName} (${user.roleTitle})`, 'success');

    if (user.role === 'SuperAdmin') loadUsersList();
  } catch (err) {
    showToast('No se pudo iniciar sesión con esas credenciales.', 'error');
  }
}

async function handleCustomLogin(e) {
  e.preventDefault();
  const u = document.getElementById('login-username').value.trim();
  const p = document.getElementById('login-password').value.trim();
  await quickLogin(u, p);
}

// ===================================================================
// CONFIGURACIÓN DINÁMICA DE EMPRESA, CIUDADES, PRECIOS Y HORARIOS
// ===================================================================

async function loadSystemConfig() {
  try {
    const res = await fetch(`${API_BASE}/api/config`, {
      headers: getAuthHeaders()
    });
    const cfg = await res.json();

    state.companyName = cfg.companyName || 'ATLANTIC EXPRESS';
    state.originCity = cfg.originCity || 'New York';
    state.destinationCity = cfg.destinationCity || 'Providence';
    state.passengerFare = cfg.basePassengerPrice || 50.00;
    state.schedules = cfg.schedules || ["06:00 AM", "02:00 PM", "05:00 PM"];

    // Si el horario seleccionado ya no existe, seleccionar el primero
    if (!state.schedules.includes(state.tripTime)) {
      state.tripTime = state.schedules[0] || "06:00 AM";
    }

    // Actualizar identidad de la empresa y ciudades en toda la interfaz
    const headerCompany = document.getElementById('header-company-name');
    const headerSubtitle = document.getElementById('header-route-subtitle');
    const btnNy = document.getElementById('btn-dir-ny-pvd');
    const btnPvd = document.getElementById('btn-dir-pvd-ny');
    const driverDirSelect = document.getElementById('driver-direction');
    const cfgCompanyInput = document.getElementById('config-company-name');
    const cfgOriginInput = document.getElementById('config-origin-city');
    const cfgDestInput = document.getElementById('config-destination-city');

    if (headerCompany) headerCompany.textContent = state.companyName;
    if (headerSubtitle) headerSubtitle.textContent = `${state.originCity} ⇄ ${state.destinationCity}`;
    if (btnNy) btnNy.textContent = `${state.originCity} → ${state.destinationCity}`;
    if (btnPvd) btnPvd.textContent = `${state.destinationCity} → ${state.originCity}`;
    if (driverDirSelect) {
      const currentVal = driverDirSelect.value || 'NY_TO_PVD';
      driverDirSelect.innerHTML = `
        <option value="NY_TO_PVD">${escapeHtml(state.originCity)} → ${escapeHtml(state.destinationCity)}</option>
        <option value="PVD_TO_NY">${escapeHtml(state.destinationCity)} → ${escapeHtml(state.originCity)}</option>
      `;
      driverDirSelect.value = currentVal;
    }
    if (cfgCompanyInput) cfgCompanyInput.value = state.companyName;
    if (cfgOriginInput) cfgOriginInput.value = state.originCity;
    if (cfgDestInput) cfgDestInput.value = state.destinationCity;

    // Actualizar etiquetas de precios en la interfaz
    const headerPrice = document.getElementById('header-price-display');
    const formPriceBadge = document.getElementById('form-price-badge');
    const ratePersonLabel = document.getElementById('rate-per-person-label');
    const configPriceInput = document.getElementById('config-price-input');

    if (headerPrice) headerPrice.textContent = `$${state.passengerFare.toFixed(2)}`;
    if (formPriceBadge) formPriceBadge.textContent = `$${state.passengerFare.toFixed(2)}`;
    if (ratePersonLabel) ratePersonLabel.textContent = `$${state.passengerFare.toFixed(2)}`;
    if (configPriceInput) configPriceInput.value = state.passengerFare.toFixed(2);

    renderDynamicScheduleButtons();
    renderDriverTimeSelect();
    renderManageSchedulesList();
    calculateTotal();
  } catch (err) {
    console.error('Error cargando configuración:', err);
  }
}

async function saveBranding(e) {
  e.preventDefault();
  const companyName = document.getElementById('config-company-name').value.trim();
  const originCity = document.getElementById('config-origin-city').value.trim();
  const destinationCity = document.getElementById('config-destination-city').value.trim();

  if (!companyName || !originCity || !destinationCity) {
    showToast('Completa el nombre de la empresa y ambas ciudades.', 'error');
    return;
  }

  try {
    const res = await fetch(`${API_BASE}/api/config/branding`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ companyName, originCity, destinationCity })
    });

    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.message || 'Error al actualizar datos de la empresa');
    }

    showToast(`Empresa actualizada: ${companyName} (${originCity} ⇄ ${destinationCity})`, 'success');
    await loadSystemConfig();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

function renderDynamicScheduleButtons() {
  const container = document.getElementById('dynamic-schedules-container');
  if (!container) return;

  container.innerHTML = state.schedules.map(time => {
    const isSelected = (time === state.tripTime);
    const activeClass = 'time-btn active border-2 border-blue-600 bg-blue-50 text-blue-800 font-extrabold text-xs py-2 px-3 rounded-xl text-center transition-all shadow-sm';
    const inactiveClass = 'time-btn border-2 border-slate-200 hover:border-slate-300 text-slate-600 font-bold text-xs py-2 px-3 rounded-xl text-center transition-all';
    
    return `
      <button type="button" onclick="setTripTime('${time}')" class="${isSelected ? activeClass : inactiveClass}">
        ${time.replace(/^0/, '')}
      </button>
    `;
  }).join('');

  const badge = document.getElementById('selected-time-badge');
  if (badge) badge.textContent = state.tripTime.replace(/^0/, '');
}

function renderDriverTimeSelect() {
  const select = document.getElementById('driver-time');
  if (!select) return;

  select.innerHTML = state.schedules.map(time => `
    <option value="${time}">${time.replace(/^0/, '')}</option>
  `).join('');
}

function renderManageSchedulesList() {
  const container = document.getElementById('schedules-manage-list');
  if (!container) return;

  if (state.schedules.length === 0) {
    container.innerHTML = '<div class="text-xs text-slate-400">No hay horarios configurados.</div>';
    return;
  }

  container.innerHTML = state.schedules.map(time => `
    <div class="p-2.5 bg-slate-50 border border-slate-200 rounded-xl flex items-center justify-between text-xs">
      <div class="font-extrabold text-slate-900 flex items-center gap-2">
        <i class="fa-solid fa-clock text-blue-600"></i>
        <span>${time}</span>
      </div>
      <button onclick="removeSchedule('${time}')" class="text-rose-600 hover:text-rose-800 bg-rose-50 hover:bg-rose-100 font-bold px-2 py-1 rounded-lg transition-all border border-rose-200">
        <i class="fa-solid fa-trash mr-1"></i> Eliminar
      </button>
    </div>
  `).join('');
}

// Cambiar Precio del Pasaje (BusinessAdmin y SuperAdmin)
async function saveNewPrice(e) {
  e.preventDefault();
  const input = document.getElementById('config-price-input');
  const newPrice = parseFloat(input.value) || 0;

  if (newPrice <= 0) {
    showToast('El precio debe ser mayor a 0.', 'error');
    return;
  }

  try {
    const res = await fetch(`${API_BASE}/api/config/price`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ newPrice })
    });

    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.message || 'Error al actualizar precio');
    }

    showToast(`Nuevo precio guardado: $${newPrice.toFixed(2)} por persona`, 'success');
    await loadSystemConfig();
  } catch (err) {
    showToast(err.message || 'No se pudo guardar el precio.', 'error');
  }
}

// Agregar Horario (BusinessAdmin y SuperAdmin)
async function addNewSchedule(e) {
  e.preventDefault();
  const input = document.getElementById('new-schedule-input');
  const newSchedule = input.value.trim();

  if (!newSchedule) return;

  try {
    const res = await fetch(`${API_BASE}/api/config/schedules`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ newSchedule })
    });

    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.message || 'Error al agregar horario');
    }

    showToast(`Horario ${newSchedule} agregado exitosamente`, 'success');
    input.value = '';
    await loadSystemConfig();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

// Eliminar Horario (BusinessAdmin y SuperAdmin)
async function removeSchedule(time) {
  if (!confirm(`¿Eliminar el horario de salida de las ${time}?`)) return;

  try {
    const res = await fetch(`${API_BASE}/api/config/schedules/${encodeURIComponent(time)}`, {
      method: 'DELETE',
      headers: getAuthHeaders()
    });

    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.message || 'Error al eliminar horario');
    }

    showToast(`Horario ${time} eliminado.`, 'info');
    await loadSystemConfig();
  } catch (err) {
    showToast(err.message || 'No se pudo eliminar el horario.', 'error');
  }
}

// ===================================================================
// GESTIÓN DE PERFILES Y USUARIOS (SUPERADMIN ONLY)
// ===================================================================

async function loadUsersList() {
  const tbody = document.getElementById('users-table-tbody');
  if (!tbody) return;

  tbody.innerHTML = '<tr><td colspan="4" class="p-4 text-center text-slate-400">Cargando perfiles...</td></tr>';

  try {
    const res = await fetch(`${API_BASE}/api/auth/users`, {
      headers: getAuthHeaders()
    });
    if (!res.ok) throw new Error('Sin permisos');
    const users = await res.json();

    if (users.length === 0) {
      tbody.innerHTML = '<tr><td colspan="4" class="p-4 text-center text-slate-400">No hay usuarios.</td></tr>';
      return;
    }

    tbody.innerHTML = users.map(u => `
      <tr class="hover:bg-slate-50">
        <td class="p-2.5 font-mono font-bold text-slate-900">${escapeHtml(u.username)}</td>
        <td class="p-2.5 font-semibold text-slate-800">${escapeHtml(u.fullName)}</td>
        <td class="p-2.5">
          <span class="text-[10px] font-black px-2 py-0.5 rounded-full ${
            u.role === 'SuperAdmin' ? 'bg-rose-100 text-rose-800' : u.role === 'BusinessAdmin' ? 'bg-amber-100 text-amber-800' : 'bg-blue-100 text-blue-800'
          }">
            ${escapeHtml(u.roleTitle)}
          </span>
        </td>
        <td class="p-2.5 text-right">
          ${u.username.toLowerCase() !== 'superadmin' ? `
            <button onclick="deleteUserProfile(${Number(u.id)}, '${escapeHtml(u.username)}')" class="text-rose-600 hover:text-rose-800 p-1">
              <i class="fa-solid fa-trash"></i>
            </button>
          ` : '<span class="text-slate-300 text-[10px]">Protegido</span>'}
        </td>
      </tr>
    `).join('');
  } catch (err) {
    tbody.innerHTML = '<tr><td colspan="4" class="p-4 text-center text-rose-500">Error al cargar usuarios.</td></tr>';
  }
}

async function createUserProfile(e) {
  e.preventDefault();

  const fullName = document.getElementById('new-user-fullname').value.trim();
  const username = document.getElementById('new-user-username').value.trim();
  const password = document.getElementById('new-user-password').value.trim();
  const role = document.getElementById('new-user-role').value;

  try {
    const res = await fetch(`${API_BASE}/api/auth/users`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ fullName, username, password, role })
    });

    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.message || 'Error al crear usuario.');
    }

    showToast(`Perfil '${username}' creado con rol ${role}`, 'success');

    document.getElementById('new-user-fullname').value = '';
    document.getElementById('new-user-username').value = '';
    document.getElementById('new-user-password').value = '';

    loadUsersList();
  } catch (err) {
    showToast(err.message, 'error');
  }
}

async function deleteUserProfile(id, username) {
  if (!confirm(`¿Estás seguro de eliminar el perfil '${username}'?`)) return;

  try {
    const res = await fetch(`${API_BASE}/api/auth/users/${id}`, {
      method: 'DELETE',
      headers: getAuthHeaders()
    });
    if (!res.ok) throw new Error('Error al eliminar usuario');

    showToast(`Usuario '${username}' eliminado.`, 'info');
    loadUsersList();
  } catch (err) {
    showToast('No se pudo eliminar el usuario.', 'error');
  }
}

// ===================================================================
// NAVEGACIÓN Y TOMA DE VIAJES
// ===================================================================

function switchTab(tabName) {
  state.activeTab = tabName;

  document.querySelectorAll('.nav-tab-btn').forEach(btn => {
    btn.classList.remove('active', 'bg-blue-600', 'text-white', 'shadow-sm');
    btn.classList.add('text-slate-300');
  });

  const activeBtn = document.getElementById(`nav-btn-${tabName}`);
  if (activeBtn) {
    activeBtn.classList.add('active', 'bg-blue-600', 'text-white', 'shadow-sm');
    activeBtn.classList.remove('text-slate-300');
  }

  document.querySelectorAll('.tab-pane').forEach(pane => {
    pane.classList.add('hidden');
    pane.classList.remove('active');
  });

  const activePane = document.getElementById(`tab-${tabName}`);
  if (activePane) {
    activePane.classList.remove('hidden');
    activePane.classList.add('active');
  }

  if (tabName === 'driver') {
    loadDriverManifest();
  } else if (tabName === 'operator-list') {
    loadOperatorBookings();
  } else if (tabName === 'user-management') {
    loadUsersList();
  }
}

function setDirection(dir) {
  state.direction = dir;
  const btnNy = document.getElementById('btn-dir-ny-pvd');
  const btnPvd = document.getElementById('btn-dir-pvd-ny');

  if (dir === 'NY_TO_PVD') {
    btnNy.className = 'route-btn active border-2 border-blue-600 bg-blue-50 text-blue-800 font-extrabold text-xs py-2 rounded-xl text-center transition-all';
    btnPvd.className = 'route-btn border-2 border-slate-200 hover:border-slate-300 text-slate-600 font-bold text-xs py-2 rounded-xl text-center transition-all';
  } else {
    btnPvd.className = 'route-btn active border-2 border-blue-600 bg-blue-50 text-blue-800 font-extrabold text-xs py-2 rounded-xl text-center transition-all';
    btnNy.className = 'route-btn border-2 border-slate-200 hover:border-slate-300 text-slate-600 font-bold text-xs py-2 rounded-xl text-center transition-all';
  }
}

function setQuickDate(offsetDays) {
  const d = new Date();
  d.setDate(d.getDate() + offsetDays);
  const formatted = d.toISOString().split('T')[0];
  state.date = formatted;

  const dateInput = document.getElementById('booking-date');
  if (dateInput) dateInput.value = formatted;

  document.querySelectorAll('.quick-date-btn').forEach((btn, idx) => {
    if (idx === offsetDays) {
      btn.className = 'quick-date-btn font-bold px-2 py-0.5 rounded bg-blue-600 text-white';
    } else {
      btn.className = 'quick-date-btn font-bold px-2 py-0.5 rounded bg-slate-100 text-slate-700 hover:bg-slate-200';
    }
  });
}

function onDateChange() {
  const dateInput = document.getElementById('booking-date');
  if (dateInput) state.date = dateInput.value;
}

function setTripTime(time) {
  if (time === '6:00 AM') time = '06:00 AM';
  if (time === '2:00 PM') time = '02:00 PM';
  if (time === '5:00 PM') time = '05:00 PM';

  state.tripTime = time;

  const hiddenInput = document.getElementById('booking-time');
  if (hiddenInput) hiddenInput.value = time;

  const badge = document.getElementById('selected-time-badge');
  if (badge) badge.textContent = time.replace(/^0/, '');

  renderDynamicScheduleButtons();
  showToast(`Horario seleccionado: ${time.replace(/^0/, '')}`, 'info');
}

function changePassengerCount(delta) {
  const input = document.getElementById('passenger-count');
  let current = parseInt(input.value) || 0;
  current = Math.max(0, current + delta);
  input.value = current;
  calculateTotal();
}

function togglePackageFields() {
  const check = document.getElementById('has-package-check');
  const fields = document.getElementById('package-fields');
  state.hasPackages = check.checked;

  if (state.hasPackages) {
    fields.classList.remove('hidden');
  } else {
    fields.classList.add('hidden');
  }
  calculateTotal();
}

function calculateTotal() {
  const pCountInput = document.getElementById('passenger-count');
  const pkgPriceInput = document.getElementById('pkg-price');
  const hasPkgCheck = document.getElementById('has-package-check');

  const pCount = parseInt(pCountInput ? pCountInput.value : 1) || 0;
  const hasPkg = hasPkgCheck ? hasPkgCheck.checked : false;
  const pkgPrice = hasPkg ? (parseFloat(pkgPriceInput ? pkgPriceInput.value : 0) || 0) : 0;

  state.passengerCount = pCount;
  state.hasPackages = hasPkg;
  state.packagePrice = pkgPrice;

  const pSubtotal = pCount * state.passengerFare;
  const total = pSubtotal + pkgPrice;

  const subtotalEl = document.getElementById('passenger-subtotal');
  const totalEl = document.getElementById('total-display');
  const breakdownEl = document.getElementById('total-breakdown');

  if (subtotalEl) subtotalEl.textContent = `$${pSubtotal.toFixed(2)}`;
  if (totalEl) totalEl.textContent = `$${total.toFixed(2)}`;

  if (breakdownEl) {
    let text = `${pCount} pasajero(s) × $${state.passengerFare.toFixed(2)} ($${pSubtotal.toFixed(2)})`;
    if (hasPkg && pkgPrice > 0) {
      text += ` + Paquete ($${pkgPrice.toFixed(2)})`;
    }
    breakdownEl.textContent = text;
  }

  return total;
}

async function submitBooking(e) {
  e.preventDefault();

  const name = document.getElementById('cust-name').value.trim();
  const phone = document.getElementById('cust-phone').value.trim();
  const address = document.getElementById('cust-address').value.trim();
  const notes = document.getElementById('cust-notes').value.trim();
  const pkgDescription = document.getElementById('pkg-description').value.trim();

  if (state.passengerCount <= 0 && !state.hasPackages) {
    showToast('Ingresa al menos 1 pasajero o marca que envía un paquete.', 'error');
    return;
  }

  const payload = {
    tripDate: state.date,
    direction: state.direction,
    tripTime: state.tripTime,
    customerName: name,
    phone: phone,
    pickupAddress: address,
    passengerCount: state.passengerCount,
    hasPackages: state.hasPackages,
    packageDescription: state.hasPackages ? pkgDescription : null,
    packagePrice: state.packagePrice,
    notes: notes || null
  };

  const btn = document.getElementById('btn-submit-booking');
  btn.disabled = true;
  btn.innerHTML = '<i class="fa-solid fa-spinner fa-spin"></i> Guardando...';

  try {
    const res = await fetch(`${API_BASE}/api/bookings`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(payload)
    });

    if (!res.ok) {
      const err = await res.json();
      throw new Error(err.message || 'Error al guardar el viaje.');
    }

    const saved = await res.json();
    showToast(`¡Viaje agendado! Recoger en: ${saved.pickupAddress} ($${saved.totalAmount.toFixed(2)})`, 'success');

    document.getElementById('booking-form').reset();
    document.getElementById('passenger-count').value = 1;
    document.getElementById('has-package-check').checked = false;
    document.getElementById('package-fields').classList.add('hidden');
    calculateTotal();
  } catch (err) {
    showToast(err.message, 'error');
  } finally {
    btn.disabled = false;
    btn.innerHTML = '<i class="fa-solid fa-check text-base"></i><span>Agendar Viaje</span>';
  }
}

// ===================================================================
// HOJA PARA CHOFERES (SIN TELÉFONO)
// ===================================================================

async function loadDriverManifest() {
  const dateInput = document.getElementById('driver-date');
  const dirInput = document.getElementById('driver-direction');
  const timeInput = document.getElementById('driver-time');

  const date = dateInput ? dateInput.value : state.date;
  const dir = dirInput ? dirInput.value : state.direction;
  const time = timeInput ? timeInput.value : (state.schedules[0] || '06:00 AM');

  const stopsContainer = document.getElementById('driver-stops-list');
  const kpiContainer = document.getElementById('driver-kpi-container');

  stopsContainer.innerHTML = '<div class="text-center py-8 text-slate-400 text-xs"><i class="fa-solid fa-spinner fa-spin text-lg"></i> Cargando hoja para chofer...</div>';

  try {
    const res = await fetch(`${API_BASE}/api/driver/manifest?date=${date}&direction=${dir}&time=${encodeURIComponent(time)}`, {
      headers: getAuthHeaders()
    });
    const data = await res.json();
    state.lastManifest = data;

    kpiContainer.innerHTML = `
      <div class="bg-white p-3 rounded-xl border border-slate-200 shadow-sm">
        <span class="text-slate-400 text-[10px] font-bold uppercase block">Paradas a Recoger</span>
        <span class="text-xl font-black text-slate-900">${Number(data.totalStops)}</span>
      </div>
      <div class="bg-white p-3 rounded-xl border border-slate-200 shadow-sm">
        <span class="text-slate-400 text-[10px] font-bold uppercase block">Pasajeros a Subir</span>
        <span class="text-xl font-black text-blue-600">${Number(data.totalPassengers)}</span>
      </div>
      <div class="bg-white p-3 rounded-xl border border-slate-200 shadow-sm">
        <span class="text-slate-400 text-[10px] font-bold uppercase block">Paquetes / Bultos</span>
        <span class="text-xl font-black text-amber-600">${Number(data.totalPackages)}</span>
      </div>
      <div class="bg-white p-3 rounded-xl border border-slate-200 shadow-sm">
        <span class="text-slate-400 text-[10px] font-bold uppercase block">Total a Recaudar</span>
        <span class="text-xl font-black text-emerald-600">$${Number(data.totalMoneyToCollect).toFixed(2)}</span>
      </div>
    `;

    if (data.stops.length === 0) {
      stopsContainer.innerHTML = `
        <div class="text-center py-12 bg-white border border-dashed border-slate-300 rounded-2xl text-slate-400 text-xs">
          <i class="fa-solid fa-house-chimney-user text-3xl mb-2 text-slate-300"></i>
          <div>No hay recogidas agendadas para esta fecha y horario (${escapeHtml(time)}).</div>
        </div>
      `;
      return;
    }

    stopsContainer.innerHTML = data.stops.map(stop => `
      <div class="bg-white p-4 rounded-2xl border ${stop.pickupStatus === 'Recogido' ? 'border-emerald-300 bg-emerald-50/20' : 'border-slate-200'} shadow-sm flex flex-col md:flex-row md:items-center justify-between gap-4">
        
        <div class="flex items-start gap-3">
          <div class="w-8 h-8 rounded-xl ${stop.pickupStatus === 'Recogido' ? 'bg-emerald-600' : 'bg-slate-900'} text-white flex items-center justify-center font-black text-xs flex-shrink-0">
            ${Number(stop.stopNumber)}
          </div>

          <div class="space-y-1">
            <div class="flex items-center gap-2">
              <span class="font-extrabold text-sm text-slate-900">${escapeHtml(stop.customerName)}</span>
              <span class="text-[10px] font-bold uppercase px-2 py-0.5 rounded-full ${
                stop.passengerCount > 0 ? 'bg-blue-100 text-blue-800' : 'bg-amber-100 text-amber-800'
              }">
                ${stop.passengerCount > 0 ? `${Number(stop.passengerCount)} Pasajero(s)` : 'Solo Paquete'}
              </span>
              ${stop.hasPackages ? `<span class="text-[10px] font-bold bg-amber-100 text-amber-800 px-2 py-0.5 rounded-full"><i class="fa-solid fa-box mr-1"></i> Lleva Paquete</span>` : ''}
            </div>

            <div class="text-xs font-bold text-slate-800 flex items-center gap-1.5">
              <i class="fa-solid fa-location-dot text-rose-500"></i>
              <span class="text-sm text-slate-900">${escapeHtml(stop.pickupAddress)}</span>
            </div>

            ${stop.packageDescription ? `<div class="text-[11px] text-amber-800 font-semibold"><i class="fa-solid fa-box-open mr-1"></i> Bulto: ${escapeHtml(stop.packageDescription)}</div>` : ''}
            ${stop.notes ? `<div class="text-[11px] text-slate-600 italic bg-slate-50 px-2 py-0.5 rounded border inline-block">Nota: ${escapeHtml(stop.notes)}</div>` : ''}
          </div>
        </div>

        <div class="flex items-center justify-between md:justify-end gap-4 border-t md:border-t-0 pt-2 md:pt-0">
          <div class="text-left md:text-right">
            <span class="text-[10px] font-bold text-slate-400 uppercase block">Cobrar en la casa</span>
            <span class="text-lg font-black text-emerald-700">$${Number(stop.totalAmount).toFixed(2)}</span>
          </div>

          <div class="no-print">
            <button onclick="toggleDriverPickupStatus(${Number(stop.id)}, '${stop.pickupStatus === 'Recogido' ? 'Pendiente' : 'Recogido'}')" class="text-xs font-bold px-3 py-1.5 rounded-xl transition-all flex items-center gap-1.5 ${
              stop.pickupStatus === 'Recogido' 
                ? 'bg-emerald-600 text-white hover:bg-emerald-700' 
                : 'bg-slate-100 text-slate-700 hover:bg-slate-200 border border-slate-300'
            }">
              <i class="fa-solid ${stop.pickupStatus === 'Recogido' ? 'fa-circle-check' : 'fa-circle'} text-[11px]"></i>
              <span>${stop.pickupStatus === 'Recogido' ? 'Recogido' : 'Marcar Recogido'}</span>
            </button>
          </div>
        </div>

      </div>
    `).join('');
  } catch (err) {
    stopsContainer.innerHTML = '<div class="text-center py-8 text-rose-500 text-xs">Error al cargar la hoja para el chofer.</div>';
  }
}

async function toggleDriverPickupStatus(id, newStatus) {
  try {
    await fetch(`${API_BASE}/api/bookings/${id}/status`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ status: newStatus })
    });
    showToast(`Estado actualizado: ${newStatus}`, 'success');
    loadDriverManifest();
  } catch (err) {
    showToast('Error al actualizar estado', 'error');
  }
}

async function copyManifestForWhatsApp() {
  if (!state.lastManifest || !state.lastManifest.stops || state.lastManifest.stops.length === 0) {
    showToast('No hay paradas en esta hoja para copiar.', 'error');
    return;
  }

  const m = state.lastManifest;
  const lines = [
    `🚐 *HOJA DE RUTA - ${state.companyName}*`,
    `📍 *Ruta:* ${m.directionTitle}`,
    `📅 *Fecha:* ${m.tripDate} | ⏰ *Salida:* ${m.tripTime}`,
    `👥 *Pasajeros:* ${m.totalPassengers} | 📦 *Bultos:* ${m.totalPackages}`,
    `💵 *Total a Recaudar:* $${m.totalMoneyToCollect.toFixed(2)}`,
    `--------------------------------`
  ];

  m.stops.forEach(stop => {
    const tipo = stop.passengerCount > 0 ? `${stop.passengerCount} Pasajero(s)` : 'Solo Paquete';
    const estado = stop.pickupStatus === 'Recogido' ? '✅' : '⏳';
    lines.push(`${estado} *Parada #${stop.stopNumber}:* ${stop.customerName} (${tipo})`);
    lines.push(`🏠 *Dirección:* ${stop.pickupAddress}`);
    if (stop.hasPackages) {
      lines.push(`📦 *Paquete:* ${stop.packageDescription || 'Sí'}`);
    }
    if (stop.notes) {
      lines.push(`📝 *Nota:* ${stop.notes}`);
    }
    lines.push(`💲 *Cobrar en casa:* $${stop.totalAmount.toFixed(2)}`);
    lines.push(`--------------------------------`);
  });

  const text = lines.join('\n');

  try {
    await navigator.clipboard.writeText(text);
    showToast('¡Lista copiada (sin teléfonos)! Lista para pegar en WhatsApp.', 'success');
  } catch (err) {
    showToast('No se pudo copiar automáticamente al portapapeles.', 'error');
  }
}

// ===================================================================
// VISTA DE RESERVAS Y CANCELACIONES (TODOS LOS USUARIOS)
// ===================================================================

async function loadOperatorBookings() {
  const dateInput = document.getElementById('op-date');
  const date = dateInput ? dateInput.value : state.date;
  const tbody = document.getElementById('operator-tbody');

  tbody.innerHTML = '<tr><td colspan="10" class="p-6 text-center text-slate-400 text-xs">Cargando registros...</td></tr>';

  try {
    const res = await fetch(`${API_BASE}/api/operator/search?q=${date}`, {
      headers: getAuthHeaders()
    });
    const list = await res.json();
    renderOperatorTable(list);
  } catch (err) {
    tbody.innerHTML = '<tr><td colspan="10" class="p-6 text-center text-rose-500 text-xs">Error al cargar datos.</td></tr>';
  }
}

function handleOpSearch(event) {
  if (event.key === 'Enter') runOpSearch();
}

async function runOpSearch() {
  const query = document.getElementById('op-search-input').value.trim();
  const tbody = document.getElementById('operator-tbody');

  tbody.innerHTML = '<tr><td colspan="10" class="p-6 text-center text-slate-400 text-xs">Buscando...</td></tr>';

  try {
    const res = await fetch(`${API_BASE}/api/operator/search?q=${encodeURIComponent(query)}`, {
      headers: getAuthHeaders()
    });
    const list = await res.json();
    renderOperatorTable(list);
  } catch (err) {
    tbody.innerHTML = '<tr><td colspan="10" class="p-6 text-center text-rose-500 text-xs">Error al buscar.</td></tr>';
  }
}

function renderOperatorTable(list) {
  const tbody = document.getElementById('operator-tbody');
  if (!tbody) return;

  if (list.length === 0) {
    tbody.innerHTML = '<tr><td colspan="10" class="p-6 text-center text-slate-400 text-xs">No se encontraron reservas.</td></tr>';
    return;
  }

  const routeA = `${escapeHtml(state.originCity)} → ${escapeHtml(state.destinationCity)}`;
  const routeB = `${escapeHtml(state.destinationCity)} → ${escapeHtml(state.originCity)}`;

  tbody.innerHTML = list.map(b => `
    <tr class="hover:bg-slate-50 transition-colors">
      <td class="p-3 font-bold text-slate-900">${escapeHtml(b.tripTime)}<div class="text-[10px] text-slate-400">${escapeHtml(b.tripDate)}</div></td>
      <td class="p-3 font-semibold text-slate-700">${b.direction === 'NY_TO_PVD' ? routeA : routeB}</td>
      <td class="p-3 font-extrabold text-slate-900">${escapeHtml(b.customerName)}</td>
      <td class="p-3 font-mono font-bold text-blue-700">${escapeHtml(b.phone)}</td>
      <td class="p-3 text-slate-700 max-w-xs">${escapeHtml(b.pickupAddress)}</td>
      <td class="p-3 text-center font-bold text-blue-800">${Number(b.passengerCount)}</td>
      <td class="p-3 text-slate-600">${b.hasPackages ? `<span class="text-amber-800 font-bold">${escapeHtml(b.packageDescription || 'Sí')} ($${Number(b.packagePrice).toFixed(2)})</span>` : '<span class="text-slate-300">-</span>'}</td>
      <td class="p-3 text-right font-black text-emerald-700 text-sm">$${Number(b.totalAmount).toFixed(2)}</td>
      <td class="p-3">
        <span class="text-[10px] font-bold px-2 py-0.5 rounded-full ${
          b.pickupStatus === 'Recogido' ? 'bg-emerald-100 text-emerald-800' : b.pickupStatus === 'Cancelado' ? 'bg-rose-100 text-rose-800' : 'bg-amber-100 text-amber-800'
        }">${escapeHtml(b.pickupStatus)}</span>
      </td>
      <td class="p-3 text-right space-x-1 whitespace-nowrap">
        ${b.pickupStatus !== 'Cancelado' ? `
          <button onclick="cancelBooking(${Number(b.id)})" class="text-[11px] bg-rose-50 hover:bg-rose-100 text-rose-700 font-bold px-2 py-1 rounded border border-rose-200">
            Cancelar
          </button>
        ` : ''}
        ${state.currentUser.role !== 'Operator' ? `
          <button onclick="deleteBooking(${Number(b.id)})" class="text-[11px] text-slate-400 hover:text-rose-600 p-1">
            <i class="fa-solid fa-trash"></i>
          </button>
        ` : ''}
      </td>
    </tr>
  `).join('');
}

async function cancelBooking(id) {
  if (!confirm('¿Deseas marcar como cancelada esta reserva a petición del cliente?')) return;
  try {
    await fetch(`${API_BASE}/api/bookings/${id}/status`, {
      method: 'POST',
      headers: getAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify({ status: 'Cancelado' })
    });
    showToast('Reserva cancelada.', 'info');
    loadOperatorBookings();
  } catch (err) {
    showToast('Error al cancelar', 'error');
  }
}

async function deleteBooking(id) {
  if (!confirm('¿Eliminar permanentemente este registro?')) return;
  try {
    const res = await fetch(`${API_BASE}/api/bookings/${id}`, {
      method: 'DELETE',
      headers: getAuthHeaders()
    });
    if (!res.ok) {
      const err = await res.json().catch(() => ({}));
      throw new Error(err.message || 'No autorizado para eliminar.');
    }
    showToast('Registro eliminado.', 'info');
    loadOperatorBookings();
  } catch (err) {
    showToast(err.message || 'Error al eliminar', 'error');
  }
}

// Toast
function showToast(message, type = 'info') {
  const toast = document.getElementById('toast');
  const msgEl = document.getElementById('toast-message');
  const iconEl = document.getElementById('toast-icon');

  if (!toast || !msgEl) return;

  msgEl.textContent = message;

  if (type === 'error') {
    iconEl.className = 'fa-solid fa-triangle-exclamation text-rose-400 text-base';
  } else if (type === 'success') {
    iconEl.className = 'fa-solid fa-circle-check text-emerald-400 text-base';
  } else {
    iconEl.className = 'fa-solid fa-circle-info text-blue-400 text-base';
  }

  toast.classList.remove('translate-y-24', 'opacity-0');
  toast.classList.add('translate-y-0', 'opacity-100');

  setTimeout(() => {
    toast.classList.add('translate-y-24', 'opacity-0');
    toast.classList.remove('translate-y-0', 'opacity-100');
  }, 4000);
}
