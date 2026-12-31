// Expo config plugin: sign release APKs with OorSabha's own private upload key when it is provided, so every APK
// can be installed over the previous one. The key never lives in the repository. Gradle reads it at build time from
// environment variables (set from GitHub Actions secrets, or exported locally):
//   VILLORA_RELEASE_STORE_FILE      absolute path to the .jks keystore
//   VILLORA_RELEASE_STORE_PASSWORD  keystore password
//   VILLORA_RELEASE_KEY_ALIAS       key alias
//   VILLORA_RELEASE_KEY_PASSWORD    key password
// Without them the release build falls back to the debug key and prints a warning (local experiments only).
const { withAppBuildGradle } = require('expo/config-plugins');

const RELEASE_CONFIG = `
        release {
            def villoraStore = System.getenv('VILLORA_RELEASE_STORE_FILE')
            if (villoraStore) {
                storeFile file(villoraStore)
                storePassword System.getenv('VILLORA_RELEASE_STORE_PASSWORD')
                keyAlias System.getenv('VILLORA_RELEASE_KEY_ALIAS')
                keyPassword System.getenv('VILLORA_RELEASE_KEY_PASSWORD')
            }
        }`;

const RELEASE_SELECTION = `signingConfig System.getenv('VILLORA_RELEASE_STORE_FILE') ? signingConfigs.release : signingConfigs.debug
            if (!System.getenv('VILLORA_RELEASE_STORE_FILE')) {
                logger.warn('OorSabha: VILLORA_RELEASE_STORE_FILE is not set; this release APK is signed with the debug key.')
            }`;

function applySigning(gradle) {
  if (gradle.includes('VILLORA_RELEASE_STORE_FILE')) return gradle;
  const debugBlock = /signingConfigs \{\s*debug \{[^}]*\}/;
  if (!debugBlock.test(gradle)) {
    throw new Error('withReleaseSigning: signingConfigs.debug block not found in app/build.gradle');
  }
  let next = gradle.replace(debugBlock, (block) => block + RELEASE_CONFIG);
  const releaseUsesDebug = /(release \{[^{}]*?)signingConfig signingConfigs\.debug/;
  if (!releaseUsesDebug.test(next)) {
    throw new Error(
      'withReleaseSigning: release buildType signingConfig not found in app/build.gradle',
    );
  }
  next = next.replace(releaseUsesDebug, (_match, head) => head + RELEASE_SELECTION);
  return next;
}

module.exports = function withReleaseSigning(config) {
  return withAppBuildGradle(config, (mod) => {
    if (mod.modResults.language !== 'groovy') {
      throw new Error('withReleaseSigning: expected a Groovy app/build.gradle');
    }
    mod.modResults.contents = applySigning(mod.modResults.contents);
    return mod;
  });
};

module.exports.applySigning = applySigning;
