import com.android.builder.testing.MockableJarGenerator
import java.io.File

// Match the previous JVM tests' return-default-values behavior for Android SDK calls.
fun main(args: Array<String>) {
    MockableJarGenerator(true).createMockableJar(File(args[0]), File(args[1]))
}
