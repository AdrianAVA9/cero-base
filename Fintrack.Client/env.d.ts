/// <reference types="vite/client" />
/// <reference types="vite-plugin-pwa/vue" />
/// <reference types="vite-plugin-pwa/client" />

/** Product version from package.json, injected by Vite. */
declare const __APP_VERSION__: string
/** ISO timestamp of the build, injected by Vite. */
declare const __APP_BUILD_TIME__: string
/** Short hash of the commit the build was made from; empty when it cannot be determined. */
declare const __APP_COMMIT__: string
