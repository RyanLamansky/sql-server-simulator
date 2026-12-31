"""Settings for Django's test suite over a SQL Server the environment names (django_suite.py)."""
import os

SECRET_KEY = "not one"
USE_TZ = False
PASSWORD_HASHERS = ["django.contrib.auth.hashers.MD5PasswordHasher"]
DEFAULT_AUTO_FIELD = "django.db.models.AutoField"


def _database(name):
    return {
        "ENGINE": "mssql",
        "NAME": name,
        "HOST": os.environ["SUITE_SERVER"],
        "USER": os.environ["SUITE_USER"],
        "PASSWORD": os.environ["SUITE_PASSWORD"],
        "OPTIONS": {"driver": "ODBC Driver 18 for SQL Server", "extra_params": "TrustServerCertificate=yes;"},
    }


# A database of its own for the second alias: under TEST MIRROR both write one database over two
# connections, and MultiDbTests waits for itself, on a real server as here.
DATABASES = {"default": _database("shakedown"), "other": _database("shakedown_other")}


def _note_refusals(path):
    """Appends every statement a cursor raises for, with its error."""
    import mssql.base

    def noting(original):
        def execute(self, sql, *rest):
            try:
                return original(self, sql, *rest)
            except Exception as refused:
                with open(path, "a") as notes:
                    notes.write(f"{' '.join(str(refused).split())[:600]}\n    {' '.join(str(sql).split())[:6000]}\n")
                raise

        return execute

    wrapper = mssql.base.CursorWrapper
    wrapper.execute, wrapper.executemany = noting(wrapper.execute), noting(wrapper.executemany)


_note_refusals(os.environ["SUITE_REFUSED"])
