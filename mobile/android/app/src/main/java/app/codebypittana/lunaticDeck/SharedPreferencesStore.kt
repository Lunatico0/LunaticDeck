package app.codebypittana.lunaticDeck

import android.content.SharedPreferences

class SharedPreferencesStore(private val preferences: SharedPreferences) : KeyValueStore {
    override fun read(key: String): String? = preferences.getString(key, null)

    override fun write(entries: Map<String, String>) {
        val editor = preferences.edit()
        entries.forEach { (key, value) -> editor.putString(key, value) }
        editor.apply()
    }

    override fun remove(keys: Collection<String>) {
        val editor = preferences.edit()
        keys.forEach { editor.remove(it) }
        editor.apply()
    }
}
