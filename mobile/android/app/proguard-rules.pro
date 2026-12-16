# The page calls these by name through addJavascriptInterface, so R8 must keep them.
-keepclassmembers class com.codebypittana.LunaticDeck.** {
    @android.webkit.JavascriptInterface <methods>;
}
