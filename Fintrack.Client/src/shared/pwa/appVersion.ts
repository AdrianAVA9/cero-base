/** Version of this copy of the app, plus when and from which commit it was built. All come from the build. */
export const appBuild = {
  version: __APP_VERSION__,
  time: __APP_BUILD_TIME__,
  commit: __APP_COMMIT__,
}

/** Version as shown to the user, e.g. "v1.1.0". */
export const formatVersion = (build: { version: string } = appBuild): string => `v${build.version}`

/**
 * Build detail shown under the version, e.g. "20 dic 2026, 11:16 · 31a2ce9".
 * It tells two builds of the same version apart.
 */
export const formatBuildLabel = (build: { time: string; commit: string } = appBuild): string => {
  const builtAt = new Date(build.time)
  const date = Number.isFinite(builtAt.getTime())
    ? new Intl.DateTimeFormat('es', {
        day: 'numeric',
        month: 'short',
        year: 'numeric',
        hour: '2-digit',
        minute: '2-digit',
      }).format(builtAt)
    : 'Desconocida'

  return build.commit ? `${date} · ${build.commit}` : date
}
