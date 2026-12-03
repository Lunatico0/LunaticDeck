import java.io.File
import javax.inject.Inject

plugins {
    id("com.android.application")
}

android {
    namespace = "app.codebypittana.lunaticDeck"
    compileSdk = 36

    defaultConfig {
        applicationId = "app.codebypittana.lunaticDeck"
        minSdk = 29
        targetSdk = 36
        // The release workflow passes -PlunaticVersionName (the tag's version) and -PlunaticVersionCode
        // (X*10000 + Y*100 + Z). Without them a local build keeps these values.
        versionCode = (project.findProperty("lunaticVersionCode") as String?)?.toInt() ?: 1
        versionName = (project.findProperty("lunaticVersionName") as String?) ?: "0.1.0"
    }

    buildFeatures {
        buildConfig = true
    }

    buildTypes {
        release {
            // Signed with the debug key only so the release build installs for measuring. Real signing
            // waits for the release key, which is not generated or stored in this repository.
            signingConfig = signingConfigs.getByName("debug")
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    testImplementation("junit:junit:4.13.2")
}

/**
 * Copies Lunatic Console's tokens, the bundled typefaces and the logo from their single source under
 * lunatic/design and lunatic/brand into the generated assets, so the local pages (Find PCs, Settings and
 * the offline screen) share one copy under design/ and use the same
 * files as the web client without a second copy living in this project. Only the faces fonts.css
 * points at are copied, like the web client's build does.
 */
abstract class CopyDesignAssets : DefaultTask() {
    @get:InputFile
    @get:PathSensitive(PathSensitivity.NONE)
    abstract val tokens: RegularFileProperty

    @get:InputDirectory
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val fonts: DirectoryProperty

    @get:InputFile
    @get:PathSensitive(PathSensitivity.NONE)
    abstract val logo: RegularFileProperty

    @get:OutputDirectory
    abstract val outputDir: DirectoryProperty

    @get:Inject
    abstract val fileSystem: FileSystemOperations

    @TaskAction
    fun copy() {
        val fontsDir = fonts.get().asFile
        val fontsCss = File(fontsDir, "fonts.css").readText()
        val faces = Regex("""url\(\./([^)]+\.woff2)\)""").findAll(fontsCss).map { it.groupValues[1] }.toSet()
        val names = setOf("fonts.css", "LICENSE-BricolageGrotesque-OFL.txt", "LICENSE-GeistMono-OFL.txt") + faces
        val tokensFile = tokens.get().asFile
        val logoFile = logo.get().asFile
        fileSystem.sync {
            into(outputDir)
            into("design/fonts") {
                from(fontsDir) { include(names) }
            }
            into("design") {
                from(tokensFile)
                from(logoFile)
            }
        }
    }
}

val lunaticDir = rootProject.layout.projectDirectory.dir("../../lunatic")

val copyDesignAssets = tasks.register<CopyDesignAssets>("copyDesignAssets") {
    tokens.set(lunaticDir.file("design/tokens/lunatic-console.tokens.css"))
    fonts.set(lunaticDir.dir("design/fonts"))
    logo.set(lunaticDir.file("brand/web/icon.svg"))
}

androidComponents {
    onVariants { variant ->
        variant.sources.assets?.addGeneratedSourceDirectory(copyDesignAssets, CopyDesignAssets::outputDir)
    }
}
