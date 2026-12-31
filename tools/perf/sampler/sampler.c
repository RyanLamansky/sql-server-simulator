// Samples where a process's main thread is, by ptrace, for a machine or
// container that refuses perf_event_open: see ../README.md.
//
//   sampler <out> <after seconds> <for seconds> <every microseconds> -- <command...>
//
// <out> has a line for each sample, the instruction pointer and then the return
// addresses up the frame pointers; <out>.map is the runtime's map of what it
// compiled and <out>.maps the process's own, for resolve.py to name them.
#define _GNU_SOURCE
#include <errno.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/ptrace.h>
#include <sys/uio.h>
#include <sys/user.h>
#include <sys/wait.h>
#include <time.h>
#include <unistd.h>

static double now(void)
{
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return t.tv_sec + t.tv_nsec / 1e9;
}

static void copy(const char *from, const char *out, const char *suffix)
{
    char name[4096], block[4096];
    snprintf(name, sizeof name, "%s.%s", out, suffix);
    FILE *in = fopen(from, "r"), *to = fopen(name, "w");
    size_t read;
    while (in && to && (read = fread(block, 1, sizeof block, in)) > 0)
        fwrite(block, 1, read, to);
    if (in)
        fclose(in);
    if (to)
        fclose(to);
}

static void note(pid_t pid, FILE *out)
{
    struct user_regs_struct registers;
    ptrace(PTRACE_GETREGS, pid, 0, &registers);
    fprintf(out, "%llx", registers.rip);
    unsigned long long frame = registers.rbp, stack = registers.rsp;
    for (int depth = 0; depth < 200 && frame > stack && frame - stack < (1ull << 24); depth++)
    {
        unsigned long long saved[2];
        struct iovec here = { saved, 16 }, there = { (void *)frame, 16 };
        if (process_vm_readv(pid, &here, 1, &there, 1, 0) != 16 || saved[1] == 0)
            break;
        fprintf(out, " %llx", saved[1]);
        if (saved[0] <= frame)
            break;
        frame = saved[0];
    }
    fputc('\n', out);
}

int main(int count, char **args)
{
    if (count < 7)
    {
        fprintf(stderr, "usage: sampler <out> <after seconds> <for seconds> <every microseconds> -- <command...>\n");
        return 2;
    }
    FILE *out = fopen(args[1], "w");
    double after = atof(args[2]), length = atof(args[3]);
    struct timespec every = { 0, atoi(args[4]) * 1000L };
    pid_t pid = fork();
    if (pid == 0)
    {
        execvp(args[6], args + 6);
        perror(args[6]);
        _exit(127);
    }
    int status;
    for (double began = now(); now() - began < after; usleep(10000))
    {
        if (waitpid(pid, &status, WNOHANG) == pid)
        {
            fprintf(stderr, "%s ended before the sampling began\n", args[6]);
            return 1;
        }
    }
    if (ptrace(PTRACE_SEIZE, pid, 0, 0) < 0)
    {
        perror("ptrace");
        return 1;
    }
    long samples = 0;
    int running = 1;
    for (double began = now(); running && now() - began < length;)
    {
        nanosleep(&every, 0);
        if (ptrace(PTRACE_INTERRUPT, pid, 0, 0) < 0)
            break;
        for (int stopped = 0; !stopped;)
        {
            if (waitpid(pid, &status, __WALL) < 0 || WIFEXITED(status) || WIFSIGNALED(status))
            {
                running = 0;
                break;
            }
            if (!WIFSTOPPED(status))
                continue;
            // A signal of the process's own is passed on.
            if (status >> 16 == PTRACE_EVENT_STOP)
            {
                note(pid, out);
                samples++;
                ptrace(PTRACE_CONT, pid, 0, 0);
                stopped = 1;
            }
            else
            {
                ptrace(PTRACE_CONT, pid, 0, WSTOPSIG(status));
            }
        }
    }
    // While the process still has both.
    char name[64];
    snprintf(name, sizeof name, "/proc/%d/maps", pid);
    copy(name, args[1], "maps");
    snprintf(name, sizeof name, "/tmp/perf-%d.map", pid);
    copy(name, args[1], "map");
    ptrace(PTRACE_DETACH, pid, 0, 0);
    fprintf(stderr, "%ld samples\n", samples);
    waitpid(pid, &status, 0);
    return fclose(out);
}
