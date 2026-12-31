// The signing plugin edits the Gradle file Expo generates; this guards its text transformation.
// eslint-disable-next-line @typescript-eslint/no-require-imports
const { applySigning } = require('../plugins/withReleaseSigning') as {
  applySigning: (g: string) => string;
};

const TEMPLATE = `
    signingConfigs {
        debug {
            storeFile file('debug.keystore')
            storePassword 'android'
            keyAlias 'androiddebugkey'
            keyPassword 'android'
        }
    }
    buildTypes {
        debug {
            signingConfig signingConfigs.debug
        }
        release {
            // comment
            signingConfig signingConfigs.debug
            minifyEnabled false
        }
    }`;

describe('release signing plugin', () => {
  it('adds a release config read from environment variables and selects it for release builds', () => {
    const out = applySigning(TEMPLATE);
    expect(out).toContain("System.getenv('VILLORA_RELEASE_STORE_FILE')");
    expect(out).toContain(
      "signingConfig System.getenv('VILLORA_RELEASE_STORE_FILE') ? signingConfigs.release : signingConfigs.debug",
    );
    // Debug builds keep the debug key; no password or key material is written into the file.
    expect(out.match(/signingConfig signingConfigs\.debug\n/g)).toHaveLength(1);
    expect(out).not.toMatch(/storePassword '(?!android')/);
  });

  it('is idempotent and fails loudly if the template changes', () => {
    const once = applySigning(TEMPLATE);
    expect(applySigning(once)).toBe(once);
    expect(() => applySigning('android { }')).toThrow(/signingConfigs.debug/);
  });
});
