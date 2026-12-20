<script setup lang="ts">
import { onMounted } from 'vue'
import logo from '@/assets/logo.png'
import SurfaceCard from '@/app/components/common/SurfaceCard.vue'
import ConsentCard from '@/auth/consent/components/ConsentCard.vue'
import { useConsent } from '@/auth/consent/composables/useConsent'
import { useAuth } from '@/composables/useAuth'

const { status, clientName, redirectHost, access, submitting, errorMsg, load, allow, deny } = useConsent()
const { user } = useAuth()

onMounted(load)
</script>

<template>
  <main class="min-h-screen bg-background font-body text-on-background">
    <div class="mx-auto flex min-h-screen w-full max-w-lg flex-col justify-center px-4 py-10">
      <div class="mb-6 flex items-center gap-2">
        <img :src="logo" alt="" width="32" height="32" class="h-8 w-8 rounded-xl" />
        <span class="font-heading text-lg font-bold text-on-surface" translate="no">CeroBase</span>
      </div>

      <p v-if="status === 'loading'" role="status" class="flex items-center gap-3 text-on-surface-variant">
        <span class="material-symbols-outlined animate-spin motion-reduce:animate-none" aria-hidden="true">sync</span>
        Cargando la solicitud de acceso…
      </p>

      <ConsentCard
        v-else-if="status === 'ready'"
        :client-name="clientName"
        :user-name="user"
        :redirect-host="redirectHost"
        :access="access"
        :submitting="submitting"
        :error-msg="errorMsg"
        @allow="allow"
        @deny="deny"
      />

      <SurfaceCard v-else>
        <h1 class="font-heading text-xl font-bold text-on-surface text-balance">
          {{ status === 'invalid' ? 'Esta solicitud de acceso no es válida' : 'No se pudo cargar la solicitud de acceso' }}
        </h1>
        <p class="mt-2 text-sm text-on-surface-variant">
          <template v-if="status === 'invalid'">
            El enlace está incompleto o no proviene de CeroBase. Vuelve a la aplicación que querías conectar e inicia la conexión de nuevo.
          </template>
          <template v-else>
            La aplicación no está registrada o pidió permisos que no puede usar. Vuelve a ella e inténtalo de nuevo.
          </template>
        </p>
        <router-link
          to="/app"
          class="mt-5 inline-flex items-center gap-2 text-sm font-semibold text-primary hover:text-primary-hover focus-visible:outline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
        >
          <span class="material-symbols-outlined text-lg" aria-hidden="true">arrow_back</span>
          Ir a CeroBase
        </router-link>
      </SurfaceCard>
    </div>
  </main>
</template>
