<script setup lang="ts">
import AppButton from '@/app/components/common/AppButton.vue'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import { describeActions, type ConsentAccess } from '@/auth/consent/consentScopes'

defineProps<{
  clientName: string
  /** Signed-in account, so the user can confirm which account is being shared */
  userName: string | null
  /** Host the user returns to after deciding */
  redirectHost: string | null
  access: ConsentAccess
  submitting: boolean
  errorMsg: string
}>()

const emit = defineEmits<{
  allow: []
  deny: []
}>()
</script>

<template>
  <SurfaceCard class="!p-0">
    <header class="px-6 pt-6 sm:px-8 sm:pt-8">
      <h1 class="font-heading text-2xl font-bold leading-tight text-on-surface text-balance break-words sm:text-[28px]">
        ¿Permitir que <span translate="no">{{ clientName }}</span> acceda a tu cuenta?
      </h1>
      <p v-if="userName" class="mt-3 text-sm text-on-surface-variant">
        Sesión iniciada como <span class="font-semibold text-on-surface break-all">{{ userName }}</span>
      </p>
    </header>

    <section class="mt-6 px-6 sm:px-8" aria-labelledby="consent-access-title">
      <h2 id="consent-access-title" class="text-sm font-semibold text-on-surface-variant">
        Esta aplicación podrá:
      </h2>

      <ul class="mt-3 divide-y divide-outline-variant/40 border-y border-outline-variant/40">
        <li
          v-for="resource in access.resources"
          :key="resource.key"
          class="flex items-start gap-4 py-4"
        >
          <span class="material-symbols-outlined mt-0.5 text-on-surface-variant" aria-hidden="true">
            {{ resource.icon }}
          </span>
          <div class="min-w-0 flex-1">
            <p class="font-semibold text-on-surface">{{ resource.label }}</p>
            <p v-if="describeActions(resource)" class="mt-0.5 text-sm text-on-surface-variant">
              {{ describeActions(resource) }}
            </p>
            <!-- Deleting is irreversible: it gets its own line and tone instead of hiding in a list. -->
            <p v-if="resource.canDelete" class="mt-1 flex items-center gap-1.5 text-sm font-semibold text-error">
              <span class="material-symbols-outlined text-[18px]" aria-hidden="true">delete</span>
              Eliminar de forma permanente
            </p>
          </div>
        </li>

        <li v-for="item in access.account" :key="item" class="flex items-start gap-4 py-4">
          <span class="material-symbols-outlined mt-0.5 text-on-surface-variant" aria-hidden="true">
            person
          </span>
          <p class="min-w-0 flex-1 text-on-surface">{{ item }}</p>
        </li>

        <li v-for="scope in access.unknown" :key="scope" class="flex items-start gap-4 py-4">
          <span class="material-symbols-outlined mt-0.5 text-on-surface-variant" aria-hidden="true">
            key
          </span>
          <p class="min-w-0 flex-1 text-on-surface">
            Otro permiso: <span class="break-all font-semibold">{{ scope }}</span>
          </p>
        </li>
      </ul>
    </section>

    <footer class="px-6 pb-6 pt-6 sm:px-8 sm:pb-8">
      <p v-if="errorMsg" role="alert" class="mb-4 text-sm font-semibold text-error">
        {{ errorMsg }}
      </p>

      <div class="flex flex-col gap-3 sm:flex-row-reverse">
        <AppButton
          type="button"
          class="focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
          :loading="submitting"
          @click="emit('allow')"
        >
          Permitir acceso
        </AppButton>
        <AppButton
          type="button"
          variant="secondary"
          class="focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
          :disabled="submitting"
          @click="emit('deny')"
        >
          No permitir
        </AppButton>
      </div>

      <p class="mt-5 text-sm text-on-surface-variant">
        <template v-if="redirectHost">
          Después de elegir volverás a <span class="font-semibold text-on-surface break-all">{{ redirectHost }}</span>.
        </template>
        Permite el acceso solo si confías en esta aplicación.
      </p>
    </footer>
  </SurfaceCard>
</template>
