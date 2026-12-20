<script setup lang="ts">
import { computed, ref } from 'vue';
import SurfaceCard from '@/app/components/common/SurfaceCard.vue';
import {
  applyUpdate,
  checkForUpdate,
  isCheckingForUpdate,
  isUpdateAvailable,
  type UpdateCheckResult,
} from '@/shared/pwa/appUpdate';
import { formatBuildLabel, formatVersion } from '@/shared/pwa/appVersion';

const version = formatVersion();
const buildLabel = formatBuildLabel();

const lastResult = ref<UpdateCheckResult | null>(null);
const isInstalling = ref(false);

const status = computed(() => {
  if (isUpdateAvailable.value) return 'Hay una versión nueva lista para instalar.';
  if (isCheckingForUpdate.value) return 'Buscando actualizaciones…';

  switch (lastResult.value) {
    case 'upToDate':
      return 'Tienes la versión más reciente.';
    case 'failed':
      return 'No se pudo comprobar. Revisa tu conexión e inténtalo de nuevo.';
    case 'unsupported':
      return 'Este navegador no permite comprobar actualizaciones desde aquí.';
    default:
      return 'Las versiones nuevas se instalan solas. También puedes buscarlas aquí.';
  }
});

async function handleCheck() {
  lastResult.value = await checkForUpdate();
  // The user asked for the update, so install it right away instead of asking a second time.
  if (lastResult.value === 'available') await handleInstall();
}

async function handleInstall() {
  isInstalling.value = true;
  try {
    await applyUpdate();
  } finally {
    isInstalling.value = false;
  }
}
</script>

<template>
  <section class="space-y-4" aria-labelledby="settings-version-title">
    <h3
      id="settings-version-title"
      class="font-headline text-xs font-black uppercase tracking-[0.2em] text-on-surface-variant px-1"
    >
      Versión
    </h3>
    <SurfaceCard class="!p-5 space-y-4">
      <div class="flex items-center gap-4 min-w-0">
        <span class="material-symbols-outlined text-on-surface-variant shrink-0" aria-hidden="true">
          system_update
        </span>
        <div class="min-w-0">
          <p class="font-body font-medium text-on-surface">
            Versión instalada
            <span class="font-headline font-bold text-primary-container tabular-nums" translate="no">{{ version }}</span>
          </p>
          <p class="text-xs text-on-surface-variant tabular-nums truncate">{{ buildLabel }}</p>
        </div>
      </div>

      <p class="text-sm text-on-surface-variant leading-relaxed" role="status">{{ status }}</p>

      <button
        v-if="isUpdateAvailable"
        type="button"
        class="w-full h-11 rounded-xl bg-primary-container text-on-primary font-bold text-sm transition-all hover:brightness-110 disabled:opacity-50 focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary-container"
        :disabled="isInstalling"
        @click="handleInstall"
      >
        {{ isInstalling ? 'Actualizando…' : 'Actualizar ahora' }}
      </button>
      <button
        v-else
        type="button"
        class="w-full h-11 rounded-xl bg-surface-container-high text-on-surface font-bold text-sm transition-colors hover:bg-surface-variant disabled:opacity-50 focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary-container"
        :disabled="isCheckingForUpdate"
        @click="handleCheck"
      >
        {{ isCheckingForUpdate ? 'Buscando…' : 'Buscar actualizaciones' }}
      </button>
    </SurfaceCard>
  </section>
</template>
